using System.Diagnostics;
using VK.Blocks.Core;

namespace VK.Blocks.Testing;

/// <summary>
/// Deterministic <see cref="TimeProvider"/> supporting virtual time advancement and
/// <see cref="ITimer"/> callbacks (for <see cref="CancellationTokenSource"/> timeouts) in tests.
/// </summary>
public sealed class VKFakeTimeProvider : TimeProvider
{
    private readonly Lock _lock = new();
    private readonly List<FakeTimer> _timers = [];
    private DateTimeOffset _utcNow;

    /// <summary>
    /// Initializes a new instance of the <see cref="VKFakeTimeProvider"/> class.
    /// </summary>
    /// <param name="startUtcNow">Optional initial UTC timestamp. Defaults to 2026-01-01T00:00:00Z.</param>
    public VKFakeTimeProvider(DateTimeOffset? startUtcNow = null)
    {
        _utcNow = startUtcNow ?? new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }

    /// <summary>
    /// Gets the number of currently active (non-disposed, armed) timers.
    /// </summary>
    public int ActiveTimerCount
    {
        get
        {
            lock (_lock)
            {
                return _timers.Count(static t => t.IsArmed);
            }
        }
    }

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow()
    {
        lock (_lock)
        {
            return _utcNow;
        }
    }

    /// <inheritdoc />
    public override long GetTimestamp()
    {
        lock (_lock)
        {
            return _utcNow.UtcTicks;
        }
    }

    /// <summary>
    /// Sets the current UTC timestamp without firing elapsed timers.
    /// </summary>
    /// <param name="utcNow">The new UTC timestamp.</param>
    public void SetUtcNow(DateTimeOffset utcNow)
    {
        lock (_lock)
        {
            _utcNow = utcNow;
        }
    }

    /// <summary>
    /// Advances the virtual clock by <paramref name="delta"/> and invokes any timers whose due time has elapsed.
    /// </summary>
    /// <param name="delta">Non-negative duration to advance.</param>
    public void Advance(TimeSpan delta)
    {
        if (delta < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(delta), delta, "Delta must be non-negative.");
        }

        List<(TimerCallback Callback, object? State)> dueCallbacks = [];

        lock (_lock)
        {
            _utcNow = _utcNow.Add(delta);
            long nowTicks = _utcNow.UtcTicks;

            foreach (FakeTimer timer in _timers)
            {
                timer.CollectDueCallbacks(nowTicks, dueCallbacks);
            }
        }

        foreach (var (callback, state) in dueCallbacks)
        {
            callback(state);
        }
    }

    /// <summary>
    /// Waits asynchronously until at least <paramref name="expectedCount"/> armed timers are registered.
    /// Useful for synchronizing with async <see cref="CancellationTokenSource"/> timeouts before calling <see cref="Advance"/>.
    /// </summary>
    /// <param name="expectedCount">Minimum active timer count to wait for.</param>
    /// <param name="timeout">Maximum real-time wait duration.</param>
    /// <param name="cancellationToken">Optional cancellation token.</param>
    /// <returns><see langword="true"/> if the condition was met before <paramref name="timeout"/>; otherwise <see langword="false"/>.</returns>
    public async Task<bool> WaitForActiveTimersAsync(
        int expectedCount = 1,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        TimeSpan maxWait = timeout ?? TimeSpan.FromSeconds(5);
        long start = Stopwatch.GetTimestamp();

        while (ActiveTimerCount < expectedCount)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(start) >= maxWait)
            {
                return false;
            }

            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        VKGuard.NotNull(callback);

        lock (_lock)
        {
            var timer = new FakeTimer(this, callback, state, dueTime, period, _utcNow.UtcTicks);
            _timers.Add(timer);
            return timer;
        }
    }

    private void RemoveTimer(FakeTimer timer)
    {
        lock (_lock)
        {
            _timers.Remove(timer);
        }
    }

    private sealed class FakeTimer : ITimer
    {
        private readonly VKFakeTimeProvider _owner;
        private readonly TimerCallback _callback;
        private readonly object? _state;
        private long _nextDueTicks;
        private long _periodTicks;
        private bool _disposed;

        public FakeTimer(
            VKFakeTimeProvider owner,
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period,
            long nowTicks)
        {
            _owner = owner;
            _callback = callback;
            _state = state;
            UpdateSchedule(dueTime, period, nowTicks);
        }

        public bool IsArmed => !_disposed && _nextDueTicks != long.MaxValue;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (_owner._lock)
            {
                if (_disposed)
                {
                    return false;
                }

                UpdateSchedule(dueTime, period, _owner._utcNow.UtcTicks);
                return true;
            }
        }

        public void CollectDueCallbacks(long nowTicks, List<(TimerCallback Callback, object? State)> output)
        {
            if (_disposed || _nextDueTicks > nowTicks)
            {
                return;
            }

            output.Add((_callback, _state));

            if (_periodTicks > 0)
            {
                _nextDueTicks = nowTicks + _periodTicks;
            }
            else
            {
                _nextDueTicks = long.MaxValue;
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _nextDueTicks = long.MaxValue;
            _owner.RemoveTimer(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        private void UpdateSchedule(TimeSpan dueTime, TimeSpan period, long nowTicks)
        {
            _nextDueTicks = dueTime == Timeout.InfiniteTimeSpan
                ? long.MaxValue
                : nowTicks + Math.Max(0L, dueTime.Ticks);

            _periodTicks = period == Timeout.InfiniteTimeSpan || period <= TimeSpan.Zero
                ? 0L
                : period.Ticks;
        }
    }
}
