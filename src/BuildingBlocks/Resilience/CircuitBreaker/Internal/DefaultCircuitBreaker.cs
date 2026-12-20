using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Diagnostics.Internal;

namespace VK.Blocks.Resilience.CircuitBreaker.Internal;

// [AP.01] sealed
internal sealed class DefaultCircuitBreaker : IVKCircuitBreaker
{
    private sealed class BreakerState
    {
        public VKCircuitState State { get; set; } = VKCircuitState.Closed;
        public DateTimeOffset? CooldownUntil { get; set; }
        public int HalfOpenTrialInFlight { get; set; }
        public int ConsecutiveFailures { get; set; }
        public int FailureCount { get; set; }
        public int SlowCallCount { get; set; }
        public string? LastFailureReason { get; set; }
        public string? IsolatedReason { get; set; }
        public Queue<(DateTimeOffset Timestamp, bool IsSuccess, bool IsSlow)> RecentExecutions { get; } = new();
        public object LockObject { get; } = new();
    }

    private const int MaxTrackedKeys = 4096;
    private static readonly TimeSpan s_evictionSweepCooldown = TimeSpan.FromSeconds(5);
    private static readonly VKCircuitBreakerOptions s_defaultOptions = new();

    private readonly ConcurrentDictionary<string, BreakerState> _states = new();
    private readonly VKCircuitBreakerOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly IOptionsMonitor<VKCircuitBreakerOptions>? _optionsMonitor;
    private readonly ILogger<DefaultCircuitBreaker>? _logger;
    private long _lastEvictionSweepTicks;

    /// <inheritdoc />
    public event Action<string, VKCircuitState, VKCircuitState, TimeSpan?>? StateChanged;

    public DefaultCircuitBreaker(
        VKCircuitBreakerOptions options,
        TimeProvider? timeProvider = null,
        IOptionsMonitor<VKCircuitBreakerOptions>? optionsMonitor = null,
        ILogger<DefaultCircuitBreaker>? logger = null)
    {
        _options = VKGuard.NotNull(options);
        _timeProvider = timeProvider ?? TimeProvider.System;
        _optionsMonitor = optionsMonitor;
        _logger = logger;
    }

    private VKCircuitBreakerOptions CurrentOptions
    {
        get
        {
            if (_optionsMonitor is null)
            {
                return _options;
            }

            var monitored = _optionsMonitor.CurrentValue;
            if (!Equals(monitored, s_defaultOptions) || Equals(_options, s_defaultOptions))
            {
                return monitored;
            }

            return _options;
        }
    }

    /// <inheritdoc />
    public VKCircuitState GetState(string key)
    {
        // [AP.01] boundary guard
        VKGuard.NotNullOrWhiteSpace(key);

        if (!_states.TryGetValue(key, out var state))
        {
            return VKCircuitState.Closed;
        }

        var now = _timeProvider.GetUtcNow();

        lock (state.LockObject)
        {
            if (state.State == VKCircuitState.Open && state.CooldownUntil.HasValue && now >= state.CooldownUntil.Value)
            {
                return VKCircuitState.HalfOpen;
            }

            return state.State;
        }
    }

    /// <inheritdoc />
    public VKCircuitHealthSnapshot GetSnapshot(string key)
    {
        // [AP.01] boundary guard
        VKGuard.NotNullOrWhiteSpace(key);

        if (!_states.TryGetValue(key, out var state))
        {
            return new VKCircuitHealthSnapshot
            {
                Key = key,
                State = VKCircuitState.Closed,
                RemainingCooldown = TimeSpan.Zero
            };
        }

        var options = CurrentOptions;
        var now = _timeProvider.GetUtcNow();

        lock (state.LockObject)
        {
            CleanExpiredExecutions(state, now, options.SamplingDuration);

            var effectiveState = state.State;
            if (effectiveState == VKCircuitState.Open && state.CooldownUntil.HasValue && now >= state.CooldownUntil.Value)
            {
                effectiveState = VKCircuitState.HalfOpen;
            }

            var remainingCooldown = effectiveState == VKCircuitState.Open && state.CooldownUntil.HasValue && state.CooldownUntil.Value > now
                ? state.CooldownUntil.Value - now
                : TimeSpan.Zero;

            int totalCalls = state.RecentExecutions.Count;
            double failureRate = totalCalls > 0 ? (double)state.FailureCount / totalCalls : 0.0;
            double slowCallRate = totalCalls > 0 ? (double)state.SlowCallCount / totalCalls : 0.0;

            return new VKCircuitHealthSnapshot
            {
                Key = key,
                State = effectiveState,
                CooldownUntil = effectiveState == VKCircuitState.Open ? state.CooldownUntil : null,
                RemainingCooldown = remainingCooldown,
                ConsecutiveFailures = state.ConsecutiveFailures,
                FailureRate = failureRate,
                SlowCallRate = slowCallRate,
                HalfOpenTrialsInFlight = state.HalfOpenTrialInFlight,
                LastFailureReason = state.LastFailureReason,
                IsolatedReason = state.IsolatedReason
            };
        }
    }

    /// <inheritdoc />
    public DateTimeOffset? GetCooldownUntil(string key)
    {
        // [AP.01] boundary guard
        VKGuard.NotNullOrWhiteSpace(key);

        if (!_states.TryGetValue(key, out var state))
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();

        lock (state.LockObject)
        {
            if (state.State == VKCircuitState.Open && state.CooldownUntil.HasValue && state.CooldownUntil.Value > now)
            {
                return state.CooldownUntil;
            }

            return null;
        }
    }

    /// <inheritdoc />
    public bool IsAllowed(string key) => IsAllowed(key, halfOpenPermittedCalls: null);

    /// <inheritdoc />
    public bool IsAllowed(string key, int? halfOpenPermittedCalls = null)
    {
        // [AP.01] boundary guard
        VKGuard.NotNullOrWhiteSpace(key);

        var options = CurrentOptions;
        var state = GetOrCreateState(key);
        var now = _timeProvider.GetUtcNow();

        bool allowed;
        bool transitionedToHalfOpen = false;
        bool rejected = false;

        lock (state.LockObject)
        {
            if (state.State == VKCircuitState.Isolated)
            {
                allowed = false;
                rejected = true;
            }
            else if (state.State == VKCircuitState.Open)
            {
                if (state.CooldownUntil.HasValue && now >= state.CooldownUntil.Value)
                {
                    // Transition to HalfOpen on cooldown expiration
                    state.State = VKCircuitState.HalfOpen;
                    state.HalfOpenTrialInFlight = 1;
                    allowed = true;
                    transitionedToHalfOpen = true;
                }
                else
                {
                    allowed = false;
                    rejected = true;
                }
            }
            else if (state.State == VKCircuitState.HalfOpen)
            {
                int permittedCalls = Math.Max(1, halfOpenPermittedCalls ?? options.PermittedNumberOfCallsInHalfOpenState);
                if (state.HalfOpenTrialInFlight < permittedCalls)
                {
                    state.HalfOpenTrialInFlight++;
                    allowed = true;
                }
                else
                {
                    allowed = false;
                    rejected = true;
                }
            }
            else
            {
                allowed = true;
            }
        }

        if (transitionedToHalfOpen)
        {
            ResilienceDiagnostics.RecordCircuitStateChange(-1);
            StateChanged?.Invoke(key, VKCircuitState.Open, VKCircuitState.HalfOpen, null);
        }
        else if (rejected)
        {
            ResilienceDiagnostics.RecordRejection("circuit_breaker", key);
        }

        return allowed;
    }

    /// <inheritdoc />
    public void RecordSuccess(string key, int? failureThreshold = null, Action<string>? onReset = null)
    {
        _ = failureThreshold;
        RecordSuccessCore(key, elapsed: null, slowCallMinimumThroughput: null, slowCallDurationThreshold: null, onReset: onReset);
    }

    /// <inheritdoc />
    public void RecordFailure(
        string key,
        Exception ex,
        TimeSpan? cooldownDuration = null,
        int? failureThreshold = null,
        double? failureRatio = null,
        Action<string, TimeSpan>? onBreak = null)
    {
        // [AP.01] boundary guard
        VKGuard.NotNull(ex);

        RecordFailureCore(
            key,
            elapsed: null,
            failureReason: ex.Message,
            cooldownDuration: cooldownDuration,
            failureThreshold: failureThreshold,
            failureRatio: failureRatio,
            onBreak: onBreak);
    }

    /// <inheritdoc />
    public void RecordOutcome(
        string key,
        bool isSuccess,
        TimeSpan? elapsed = null,
        string? failureReason = null,
        TimeSpan? cooldownDuration = null,
        int? minimumThroughput = null,
        double? failureRatio = null,
        int? slowCallMinimumThroughput = null,
        TimeSpan? slowCallDurationThreshold = null)
    {
        if (isSuccess)
        {
            _ = failureRatio;
            RecordSuccessCore(key, elapsed, slowCallMinimumThroughput, slowCallDurationThreshold, onReset: null);
            return;
        }

        RecordFailureCore(
            key,
            elapsed,
            failureReason,
            cooldownDuration,
            failureThreshold: minimumThroughput,
            failureRatio: failureRatio,
            onBreak: null,
            slowCallMinimumThroughput: slowCallMinimumThroughput,
            slowCallDurationThreshold: slowCallDurationThreshold);
    }

    /// <inheritdoc />
    public void RecordCooldown(string key, TimeSpan cooldownDuration, string? reason = null)
    {
        // [AP.01] boundary guard
        VKGuard.NotNullOrWhiteSpace(key);

        if (cooldownDuration <= TimeSpan.Zero)
        {
            return;
        }

        var state = GetOrCreateState(key);
        var now = _timeProvider.GetUtcNow();

        VKCircuitState? previousStateForEvent = null;
        VKCircuitState? newStateForEvent = null;
        int openDelta = 0;

        lock (state.LockObject)
        {
            if (state.State == VKCircuitState.Isolated)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(reason))
            {
                state.LastFailureReason = reason;
            }

            var candidate = now.Add(cooldownDuration);
            if (state.State == VKCircuitState.Open)
            {
                bool wasExpired = state.CooldownUntil.HasValue && now >= state.CooldownUntil.Value;
                if (wasExpired || !state.CooldownUntil.HasValue || candidate > state.CooldownUntil.Value)
                {
                    state.CooldownUntil = candidate;
                }

                if (wasExpired)
                {
                    previousStateForEvent = VKCircuitState.HalfOpen;
                    newStateForEvent = VKCircuitState.Open;
                }
            }
            else
            {
                previousStateForEvent = state.State;
                newStateForEvent = VKCircuitState.Open;
                openDelta = 1;
                TripCircuitLocked(state, now, cooldownDuration);
            }
        }

        if (openDelta != 0)
        {
            ResilienceDiagnostics.RecordCircuitStateChange(openDelta);
        }

        if (previousStateForEvent.HasValue && newStateForEvent.HasValue)
        {
            StateChanged?.Invoke(key, previousStateForEvent.Value, newStateForEvent.Value, cooldownDuration);
            ResilienceDiagnostics.RecordStrategyExecution("circuit_breaker_tripped", false);
            _logger?.LogCircuitBreakerTripped(key, cooldownDuration.TotalSeconds, Activity.Current?.TraceId.ToString());
        }
    }

    /// <inheritdoc />
    public void Isolate(string key, string? reason = null, Action<string>? onIsolate = null)
    {
        // [AP.01] boundary guard
        VKGuard.NotNullOrWhiteSpace(key);

        var state = GetOrCreateState(key);
        VKCircuitState previousState;
        bool wasOpen;

        lock (state.LockObject)
        {
            previousState = state.State;
            wasOpen = previousState == VKCircuitState.Open;

            state.State = VKCircuitState.Isolated;
            state.CooldownUntil = null;
            state.HalfOpenTrialInFlight = 0;
            state.IsolatedReason = reason;
            ClearExecutions(state);
        }

        if (wasOpen)
        {
            ResilienceDiagnostics.RecordCircuitStateChange(-1);
        }

        if (previousState != VKCircuitState.Isolated)
        {
            StateChanged?.Invoke(key, previousState, VKCircuitState.Isolated, null);
            _logger?.LogCircuitBreakerIsolated(key, reason, Activity.Current?.TraceId.ToString());
        }

        onIsolate?.Invoke(key);
    }

    /// <inheritdoc />
    public void Reset(string key, Action<string>? onReset = null)
    {
        // [AP.01] boundary guard
        VKGuard.NotNullOrWhiteSpace(key);

        var state = GetOrCreateState(key);
        VKCircuitState previousState;
        bool wasOpen;

        lock (state.LockObject)
        {
            previousState = state.State;
            wasOpen = previousState == VKCircuitState.Open;

            state.State = VKCircuitState.Closed;
            state.CooldownUntil = null;
            state.HalfOpenTrialInFlight = 0;
            state.ConsecutiveFailures = 0;
            state.LastFailureReason = null;
            state.IsolatedReason = null;
            ClearExecutions(state);
        }

        if (wasOpen)
        {
            ResilienceDiagnostics.RecordCircuitStateChange(-1);
        }

        if (previousState != VKCircuitState.Closed)
        {
            StateChanged?.Invoke(key, previousState, VKCircuitState.Closed, null);
            _logger?.LogCircuitBreakerReset(key, Activity.Current?.TraceId.ToString());
        }

        ResilienceDiagnostics.RecordStrategyExecution("circuit_breaker_reset", true);
        onReset?.Invoke(key);
    }

    /// <inheritdoc />
    public void ReleaseHalfOpenProbe(string key)
    {
        // [AP.01] boundary guard
        VKGuard.NotNullOrWhiteSpace(key);

        if (!_states.TryGetValue(key, out var state))
        {
            return;
        }

        lock (state.LockObject)
        {
            if (state.State == VKCircuitState.HalfOpen && state.HalfOpenTrialInFlight > 0)
            {
                state.HalfOpenTrialInFlight--;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> GetKeysOnCooldown()
    {
        var now = _timeProvider.GetUtcNow();
        var result = new List<string>();

        foreach (var pair in _states)
        {
            lock (pair.Value.LockObject)
            {
                if (pair.Value.State == VKCircuitState.Open &&
                    pair.Value.CooldownUntil.HasValue &&
                    pair.Value.CooldownUntil.Value > now)
                {
                    result.Add(pair.Key);
                }
            }
        }

        return result;
    }

    private BreakerState GetOrCreateState(string key)
    {
        if (_states.TryGetValue(key, out var existing))
        {
            return existing;
        }

        if (_states.Count >= MaxTrackedKeys)
        {
            EvictClosedKeyIfAtCapacity(_timeProvider.GetUtcNow(), CurrentOptions.SamplingDuration);
        }

        return _states.GetOrAdd(key, static _ => new BreakerState());
    }

    private void EvictClosedKeyIfAtCapacity(DateTimeOffset now, TimeSpan samplingDuration)
    {
        long lastSweepTicks = Interlocked.Read(ref _lastEvictionSweepTicks);
        if (lastSweepTicks != 0 && now.UtcTicks - lastSweepTicks < s_evictionSweepCooldown.Ticks)
        {
            return;
        }

        // Pass 1: Evict truly idle Closed entries (no recent executions and zero consecutive failures).
        foreach (var pair in _states)
        {
            if (_states.Count < MaxTrackedKeys)
            {
                return;
            }

            lock (pair.Value.LockObject)
            {
                if (pair.Value.State == VKCircuitState.Closed && pair.Value.HalfOpenTrialInFlight == 0)
                {
                    CleanExpiredExecutions(pair.Value, now, samplingDuration);
                    if (pair.Value.RecentExecutions.Count == 0 && pair.Value.ConsecutiveFailures == 0)
                    {
                        _states.TryRemove(KeyValuePair.Create(pair.Key, pair.Value));
                    }
                }
            }
        }

        // Pass 2: Fallback eviction for Closed entries with zero consecutive failures; never evict Open/HalfOpen/Isolated/failing entries.
        foreach (var pair in _states)
        {
            if (_states.Count < MaxTrackedKeys)
            {
                return;
            }

            lock (pair.Value.LockObject)
            {
                if (pair.Value.State == VKCircuitState.Closed &&
                    pair.Value.HalfOpenTrialInFlight == 0 &&
                    pair.Value.ConsecutiveFailures == 0)
                {
                    _states.TryRemove(KeyValuePair.Create(pair.Key, pair.Value));
                }
            }
        }

        if (_states.Count >= MaxTrackedKeys)
        {
            Interlocked.Exchange(ref _lastEvictionSweepTicks, now.UtcTicks);
        }
    }

    private void RecordSuccessCore(
        string key,
        TimeSpan? elapsed,
        int? slowCallMinimumThroughput,
        TimeSpan? slowCallDurationThreshold,
        Action<string>? onReset)
    {
        // [AP.01] boundary guard
        VKGuard.NotNullOrWhiteSpace(key);

        var options = CurrentOptions;
        var state = GetOrCreateState(key);
        var now = _timeProvider.GetUtcNow();
        int effectiveSlowMinThroughput = slowCallMinimumThroughput ?? options.MinimumThroughput;
        TimeSpan effectiveSlowThreshold = slowCallDurationThreshold ?? options.SlowCallDurationThreshold;
        bool isSlow = effectiveSlowThreshold > TimeSpan.Zero && elapsed.HasValue && elapsed.Value >= effectiveSlowThreshold;

        VKCircuitState? previousStateForEvent = null;
        VKCircuitState? newStateForEvent = null;
        TimeSpan? breakDurationForEvent = null;
        bool invokeReset = false;
        bool trippedBySlowCalls = false;
        int openDelta = 0;

        lock (state.LockObject)
        {
            if (state.State == VKCircuitState.Isolated)
            {
                return;
            }

            if (state.State == VKCircuitState.HalfOpen
                || (state.State == VKCircuitState.Open && state.CooldownUntil.HasValue && now >= state.CooldownUntil.Value))
            {
                if (state.State == VKCircuitState.Open)
                {
                    openDelta = -1;
                }

                previousStateForEvent = state.State;
                state.State = VKCircuitState.Closed;
                state.CooldownUntil = null;
                state.HalfOpenTrialInFlight = 0;
                state.ConsecutiveFailures = 0;
                state.LastFailureReason = null;
                ClearExecutions(state);
                newStateForEvent = VKCircuitState.Closed;
                invokeReset = true;
            }
            else if (state.State == VKCircuitState.Closed)
            {
                state.ConsecutiveFailures = 0;
                state.CooldownUntil = null;
                CleanExpiredExecutions(state, now, options.SamplingDuration);
                EnqueueExecution(state, now, isSuccess: true, isSlow: isSlow);

                int totalCalls = state.RecentExecutions.Count;
                double slowCallRate = totalCalls > 0 ? (double)state.SlowCallCount / totalCalls : 0.0;
                if (totalCalls > 0 && totalCalls >= effectiveSlowMinThroughput && slowCallRate >= options.SlowCallRateThreshold)
                {
                    var effectiveCooldown = options.DurationOfBreak;
                    previousStateForEvent = VKCircuitState.Closed;
                    newStateForEvent = VKCircuitState.Open;
                    breakDurationForEvent = effectiveCooldown;
                    openDelta = 1;
                    trippedBySlowCalls = true;
                    state.LastFailureReason ??= "Slow call rate threshold exceeded.";
                    TripCircuitLocked(state, now, effectiveCooldown);
                }
            }
        }

        if (openDelta != 0)
        {
            ResilienceDiagnostics.RecordCircuitStateChange(openDelta);
        }

        if (previousStateForEvent.HasValue && newStateForEvent.HasValue)
        {
            StateChanged?.Invoke(key, previousStateForEvent.Value, newStateForEvent.Value, breakDurationForEvent);
        }

        if (invokeReset)
        {
            ResilienceDiagnostics.RecordStrategyExecution("circuit_breaker_reset", true);
            _logger?.LogCircuitBreakerReset(key, Activity.Current?.TraceId.ToString());
            onReset?.Invoke(key);
        }
        else if (trippedBySlowCalls && breakDurationForEvent.HasValue)
        {
            ResilienceDiagnostics.RecordStrategyExecution("circuit_breaker_tripped", false);
            _logger?.LogCircuitBreakerTripped(key, breakDurationForEvent.Value.TotalSeconds, Activity.Current?.TraceId.ToString());
        }
    }

    private void RecordFailureCore(
        string key,
        TimeSpan? elapsed,
        string? failureReason,
        TimeSpan? cooldownDuration,
        int? failureThreshold,
        double? failureRatio,
        Action<string, TimeSpan>? onBreak,
        int? slowCallMinimumThroughput = null,
        TimeSpan? slowCallDurationThreshold = null)
    {
        // [AP.01] boundary guard
        VKGuard.NotNullOrWhiteSpace(key);

        var options = CurrentOptions;
        var state = GetOrCreateState(key);
        var now = _timeProvider.GetUtcNow();
        var effectiveCooldown = cooldownDuration.HasValue && cooldownDuration.Value > TimeSpan.Zero
            ? cooldownDuration.Value
            : options.DurationOfBreak;
        int effectiveMinThroughput = failureThreshold ?? options.MinimumThroughput;
        int effectiveSlowMinThroughput = slowCallMinimumThroughput ?? options.MinimumThroughput;
        double effectiveFailureRatio = failureRatio ?? options.FailureThreshold;
        TimeSpan effectiveSlowThreshold = slowCallDurationThreshold ?? options.SlowCallDurationThreshold;
        bool isSlow = effectiveSlowThreshold > TimeSpan.Zero && elapsed.HasValue && elapsed.Value >= effectiveSlowThreshold;

        VKCircuitState? previousStateForEvent = null;
        VKCircuitState? newStateForEvent = null;
        TimeSpan? breakDurationForEvent = null;
        bool invokeBreak = false;
        int openDelta = 0;

        lock (state.LockObject)
        {
            if (state.State == VKCircuitState.Isolated)
            {
                return;
            }

            state.ConsecutiveFailures++;
            if (!string.IsNullOrWhiteSpace(failureReason))
            {
                state.LastFailureReason = failureReason;
            }

            if (state.State == VKCircuitState.HalfOpen)
            {
                // Failed during probation -> immediate trip back to Open
                previousStateForEvent = VKCircuitState.HalfOpen;
                newStateForEvent = VKCircuitState.Open;
                breakDurationForEvent = effectiveCooldown;
                openDelta = 1;
                invokeBreak = true;
                TripCircuitLocked(state, now, effectiveCooldown);
            }
            else if (state.State == VKCircuitState.Open)
            {
                bool wasExpired = state.CooldownUntil.HasValue && now >= state.CooldownUntil.Value;
                var candidate = now.Add(effectiveCooldown);
                if (wasExpired || !state.CooldownUntil.HasValue || candidate > state.CooldownUntil.Value)
                {
                    state.CooldownUntil = candidate;
                }

                if (wasExpired)
                {
                    invokeBreak = true;
                    breakDurationForEvent = effectiveCooldown;
                }
            }
            else
            {
                CleanExpiredExecutions(state, now, options.SamplingDuration);
                EnqueueExecution(state, now, isSuccess: false, isSlow: isSlow);

                int totalCalls = state.RecentExecutions.Count;
                double actualFailureRate = totalCalls > 0 ? (double)state.FailureCount / totalCalls : 0.0;
                double actualSlowRate = totalCalls > 0 ? (double)state.SlowCallCount / totalCalls : 0.0;

                bool consecutiveTripped = options.ConsecutiveFailureThreshold > 0
                    && state.ConsecutiveFailures >= options.ConsecutiveFailureThreshold;
                bool ratioTripped = totalCalls > 0
                    && totalCalls >= effectiveMinThroughput
                    && actualFailureRate >= effectiveFailureRatio;
                bool slowTripped = totalCalls > 0
                    && totalCalls >= effectiveSlowMinThroughput
                    && actualSlowRate >= options.SlowCallRateThreshold;

                if (consecutiveTripped || ratioTripped || slowTripped)
                {
                    previousStateForEvent = VKCircuitState.Closed;
                    newStateForEvent = VKCircuitState.Open;
                    breakDurationForEvent = effectiveCooldown;
                    openDelta = 1;
                    invokeBreak = true;
                    TripCircuitLocked(state, now, effectiveCooldown);
                }
            }
        }

        if (openDelta != 0)
        {
            ResilienceDiagnostics.RecordCircuitStateChange(openDelta);
        }

        if (previousStateForEvent.HasValue && newStateForEvent.HasValue)
        {
            StateChanged?.Invoke(key, previousStateForEvent.Value, newStateForEvent.Value, breakDurationForEvent);
        }

        if (invokeBreak && breakDurationForEvent.HasValue)
        {
            ResilienceDiagnostics.RecordStrategyExecution("circuit_breaker_tripped", false);
            _logger?.LogCircuitBreakerTripped(key, breakDurationForEvent.Value.TotalSeconds, Activity.Current?.TraceId.ToString());
            onBreak?.Invoke(key, breakDurationForEvent.Value);
        }
    }

    private static void TripCircuitLocked(BreakerState state, DateTimeOffset now, TimeSpan effectiveCooldown)
    {
        state.State = VKCircuitState.Open;
        state.CooldownUntil = now.Add(effectiveCooldown);
        state.HalfOpenTrialInFlight = 0;
        ClearExecutions(state);
    }

    private static void EnqueueExecution(BreakerState state, DateTimeOffset timestamp, bool isSuccess, bool isSlow)
    {
        state.RecentExecutions.Enqueue((timestamp, isSuccess, isSlow));
        if (!isSuccess)
        {
            state.FailureCount++;
        }

        if (isSlow)
        {
            state.SlowCallCount++;
        }
    }

    private static void CleanExpiredExecutions(BreakerState state, DateTimeOffset now, TimeSpan samplingDuration)
    {
        var windowStart = now.Subtract(samplingDuration);
        while (state.RecentExecutions.Count > 0 && state.RecentExecutions.Peek().Timestamp < windowStart)
        {
            var expired = state.RecentExecutions.Dequeue();
            if (!expired.IsSuccess)
            {
                state.FailureCount--;
            }

            if (expired.IsSlow)
            {
                state.SlowCallCount--;
            }
        }
    }

    private static void ClearExecutions(BreakerState state)
    {
        state.RecentExecutions.Clear();
        state.FailureCount = 0;
        state.SlowCallCount = 0;
    }
}
