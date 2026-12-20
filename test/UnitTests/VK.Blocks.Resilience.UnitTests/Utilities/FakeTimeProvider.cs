namespace VK.Blocks.Resilience.UnitTests.Utilities;

/// <summary>
/// A deterministic <see cref="TimeProvider"/> with virtual timer scheduling for zero-wait resilience unit tests.
/// </summary>
public sealed class FakeTimeProvider : TimeProvider
{
    private readonly object _lock = new();
    private readonly List<FakeTimer> _timers = new();
    private DateTimeOffset _now;
    private long _nextSequence;
    private bool _pumpScheduled;
    private TaskCompletionSource<bool>? _timerScheduledSignal;

    public FakeTimeProvider() : this(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero))
    {
    }

    public FakeTimeProvider(DateTimeOffset initialTime)
    {
        _now = initialTime;
    }

    /// <summary>
    /// Gets or sets whether virtual timers automatically advance time in chronological order
    /// when scheduled via <see cref="CreateTimer"/>. Defaults to <see langword="false"/> for deterministic manual/driven control.
    /// </summary>
    public bool AutoAdvanceOnTimer { get; set; }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override DateTimeOffset GetUtcNow()
    {
        lock (_lock)
        {
            return _now;
        }
    }

    public override long GetTimestamp()
    {
        lock (_lock)
        {
            return _now.UtcTicks;
        }
    }

    public void SetUtcNow(DateTimeOffset now)
    {
        List<FakeTimer> dueTimers;
        lock (_lock)
        {
            _now = now;
            dueTimers = PopDueTimersLocked(now);
        }

        FireTimers(dueTimers);
    }

    public void Advance(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(span), "Cannot advance time backwards.");
        }

        DateTimeOffset target;
        lock (_lock)
        {
            target = _now.Add(span);
        }

        AdvanceToTarget(target);
    }

    /// <summary>
    /// Deterministically advances virtual time through scheduled timers in chronological order
    /// until <paramref name="task"/> completes or no scheduled timers remain.
    /// </summary>
    public async Task AdvanceUntilCompletedAsync(Task task, int maxSteps = 200)
    {
        for (int step = 0; step < maxSteps && !task.IsCompleted; step++)
        {
            TaskCompletionSource<bool> nextTimerSignal;
            FakeTimer? earliest = null;

            lock (_lock)
            {
                foreach (var timer in _timers)
                {
                    if (!timer.IsDisposed && (earliest is null || CompareTimers(timer, earliest) < 0))
                    {
                        earliest = timer;
                    }
                }

                if (earliest is null)
                {
                    _timerScheduledSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    nextTimerSignal = _timerScheduledSignal;
                }
                else
                {
                    if (earliest.DueAt > _now)
                    {
                        _now = earliest.DueAt;
                    }

                    RescheduleOrRemoveLocked(earliest);
                    _timerScheduledSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    nextTimerSignal = _timerScheduledSignal;
                }
            }

            earliest?.Invoke();

            if (task.IsCompleted)
            {
                break;
            }

            // Allow asynchronous continuations triggered by the fired timer to either complete the task
            // or schedule the next timer (e.g., retry backoff or attempt timeout) before advancing further.
            await Task.WhenAny(task, nextTimerSignal.Task, Task.Delay(5));
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);

        var timer = new FakeTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    private void AdvanceToTarget(DateTimeOffset target)
    {
        while (true)
        {
            FakeTimer? nextDue = null;
            lock (_lock)
            {
                foreach (var t in _timers)
                {
                    if (!t.IsDisposed && t.DueAt <= target && (nextDue is null || CompareTimers(t, nextDue) < 0))
                    {
                        nextDue = t;
                    }
                }

                if (nextDue is null)
                {
                    if (target > _now)
                    {
                        _now = target;
                    }

                    break;
                }

                if (nextDue.DueAt > _now)
                {
                    _now = nextDue.DueAt;
                }

                RescheduleOrRemoveLocked(nextDue);
            }

            nextDue.Invoke();
        }
    }

    private List<FakeTimer> PopDueTimersLocked(DateTimeOffset upTo)
    {
        var due = new List<FakeTimer>();
        for (int i = _timers.Count - 1; i >= 0; i--)
        {
            var timer = _timers[i];
            if (timer.IsDisposed)
            {
                _timers.RemoveAt(i);
                continue;
            }

            if (timer.DueAt <= upTo)
            {
                due.Add(timer);
                RescheduleOrRemoveLocked(timer);
            }
        }

        due.Sort(CompareTimers);
        return due;
    }

    private void ScheduleTimer(FakeTimer timer, TimeSpan dueTime, TimeSpan period)
    {
        bool invokeImmediately = false;
        bool shouldSchedulePump = false;
        TaskCompletionSource<bool>? signalToRelease = null;

        lock (_lock)
        {
            _timers.Remove(timer);

            if (timer.IsDisposed || dueTime == global::System.Threading.Timeout.InfiniteTimeSpan)
            {
                return;
            }

            timer.Period = period;
            if (dueTime <= TimeSpan.Zero)
            {
                if (period != global::System.Threading.Timeout.InfiniteTimeSpan && period > TimeSpan.Zero)
                {
                    timer.DueAt = _now.Add(period);
                    timer.Sequence = ++_nextSequence;
                    _timers.Add(timer);
                }

                invokeImmediately = true;
            }
            else
            {
                timer.DueAt = _now.Add(dueTime);
                timer.Sequence = ++_nextSequence;
                _timers.Add(timer);
                signalToRelease = _timerScheduledSignal;
                _timerScheduledSignal = null;

                if (AutoAdvanceOnTimer && !_pumpScheduled)
                {
                    _pumpScheduled = true;
                    shouldSchedulePump = true;
                }
            }
        }

        signalToRelease?.TrySetResult(true);

        if (invokeImmediately)
        {
            timer.Invoke();
        }

        if (shouldSchedulePump)
        {
            _ = PumpTimersAsync();
        }
    }

    private void UnregisterTimer(FakeTimer timer)
    {
        lock (_lock)
        {
            _timers.Remove(timer);
        }
    }

    private async Task PumpTimersAsync()
    {
        try
        {
            await Task.Yield();

            while (true)
            {
                FakeTimer? earliest = null;
                lock (_lock)
                {
                    if (!AutoAdvanceOnTimer)
                    {
                        _pumpScheduled = false;
                        return;
                    }

                    foreach (var timer in _timers)
                    {
                        if (!timer.IsDisposed && (earliest is null || CompareTimers(timer, earliest) < 0))
                        {
                            earliest = timer;
                        }
                    }

                    if (earliest is null)
                    {
                        _pumpScheduled = false;
                        return;
                    }

                    if (earliest.DueAt > _now)
                    {
                        _now = earliest.DueAt;
                    }

                    RescheduleOrRemoveLocked(earliest);
                }

                earliest.Invoke();
                await Task.Yield();
            }
        }
        catch
        {
            lock (_lock)
            {
                _pumpScheduled = false;
            }
        }
    }

    private void RescheduleOrRemoveLocked(FakeTimer timer)
    {
        if (!timer.IsDisposed && timer.Period != global::System.Threading.Timeout.InfiniteTimeSpan && timer.Period > TimeSpan.Zero)
        {
            timer.DueAt = _now.Add(timer.Period);
            timer.Sequence = ++_nextSequence;
        }
        else
        {
            _timers.Remove(timer);
        }
    }

    private static void FireTimers(List<FakeTimer> timers)
    {
        foreach (var timer in timers)
        {
            if (!timer.IsDisposed)
            {
                timer.Invoke();
            }
        }
    }

    private static int CompareTimers(FakeTimer left, FakeTimer right)
    {
        int cmp = left.DueAt.CompareTo(right.DueAt);
        return cmp != 0 ? cmp : left.Sequence.CompareTo(right.Sequence);
    }

    private sealed class FakeTimer(FakeTimeProvider provider, TimerCallback callback, object? state) : ITimer
    {
        public DateTimeOffset DueAt { get; set; }
        public TimeSpan Period { get; set; } = global::System.Threading.Timeout.InfiniteTimeSpan;
        public long Sequence { get; set; }
        public bool IsDisposed { get; private set; }

        public void Invoke()
        {
            if (!IsDisposed)
            {
                callback(state);
            }
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (IsDisposed)
            {
                return false;
            }

            provider.ScheduleTimer(this, dueTime, period);
            return true;
        }

        public void Dispose()
        {
            IsDisposed = true;
            provider.UnregisterTimer(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
