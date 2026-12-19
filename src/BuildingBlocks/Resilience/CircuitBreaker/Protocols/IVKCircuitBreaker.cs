using System;
using System.Collections.Generic;

namespace VK.Blocks.Resilience;

/// <summary>
/// Defines the contract for tracking and managing circuit breaker state.
/// Supports Closed, Open, HalfOpen, and Isolated states with trial execution limits and health snapshots.
/// Follows [AP.01], [CS.01].
/// </summary>
public interface IVKCircuitBreaker
{
    /// <summary>
    /// Gets the current state of the circuit breaker for the specified key.
    /// </summary>
    VKCircuitState GetState(string key);

    /// <summary>
    /// Checks if operations for the specified key are allowed (Closed or permitted HalfOpen call).
    /// </summary>
    bool IsAllowed(string key);

    /// <summary>
    /// Checks if operations for the specified key are allowed, overriding the permitted half-open trial concurrency limit.
    /// </summary>
    bool IsAllowed(string key, int? halfOpenPermittedCalls) => IsAllowed(key);

    /// <summary>
    /// Records a successful execution, resetting failure metrics or transitioning from HalfOpen to Closed.
    /// </summary>
    void RecordSuccess(string key, int? failureThreshold = null, Action<string>? onReset = null);

    /// <summary>
    /// Records a failed execution, tripping the circuit breaker if threshold is met or immediately opening if in HalfOpen.
    /// </summary>
    void RecordFailure(
        string key,
        Exception ex,
        TimeSpan? cooldownDuration = null,
        int? failureThreshold = null,
        double? failureRatio = null,
        Action<string, TimeSpan>? onBreak = null);

    /// <summary>
    /// Gets all keys that are currently in Open (cooldown) state.
    /// </summary>
    IReadOnlyList<string> GetKeysOnCooldown();

    /// <summary>
    /// Occurs when a circuit breaker transitions between states.
    /// Parameters: key, previousState, newState, cooldownDuration.
    /// </summary>
    event Action<string, VKCircuitState, VKCircuitState, TimeSpan?>? StateChanged
    {
        add { }
        remove { }
    }

    /// <summary>
    /// Gets a point-in-time health snapshot for the specified key.
    /// </summary>
    VKCircuitHealthSnapshot GetSnapshot(string key) => new()
    {
        Key = key,
        State = GetState(key),
        RemainingCooldown = TimeSpan.Zero
    };

    /// <summary>
    /// Gets the UTC timestamp until which the circuit remains in cooldown for the specified key, if open.
    /// </summary>
    DateTimeOffset? GetCooldownUntil(string key)
    {
        _ = key;
        return null;
    }

    /// <summary>
    /// Records an execution outcome (success or failure) with optional elapsed latency, failure reason, cooldown override, and threshold overrides.
    /// </summary>
    void RecordOutcome(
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
        _ = elapsed;
        _ = slowCallMinimumThroughput;
        _ = slowCallDurationThreshold;

        if (isSuccess)
        {
            _ = failureRatio;
            RecordSuccess(key, minimumThroughput);
            return;
        }

        RecordFailure(
            key,
            new InvalidOperationException(failureReason ?? "Circuit breaker execution failed."),
            cooldownDuration,
            minimumThroughput,
            failureRatio);
    }

    /// <summary>
    /// Records an explicit cooldown period (e.g., server-specified Retry-After) for the specified key.
    /// </summary>
    void RecordCooldown(string key, TimeSpan cooldownDuration, string? reason = null)
    {
        RecordFailure(
            key,
            new InvalidOperationException(reason ?? "Circuit breaker cooldown reported."),
            cooldownDuration);
    }

    /// <summary>
    /// Manually isolates the circuit breaker for the specified key, blocking all calls until reset.
    /// </summary>
    void Isolate(string key, string? reason = null, Action<string>? onIsolate = null)
    {
        _ = reason;
        onIsolate?.Invoke(key);
    }

    /// <summary>
    /// Manually resets the circuit breaker for the specified key back to Closed state.
    /// </summary>
    void Reset(string key, Action<string>? onReset = null) => RecordSuccess(key, onReset: onReset);

    /// <summary>
    /// Releases a previously acquired half-open trial probe slot (e.g., when a probe is canceled before completion).
    /// </summary>
    void ReleaseHalfOpenProbe(string key)
    {
        _ = key;
    }
}
