using System;

namespace VK.Blocks.Resilience;

/// <summary>
/// Represents an immutable point-in-time health snapshot of a circuit breaker partition.
/// Follows [AP.01], [CS.06].
/// </summary>
public sealed record VKCircuitHealthSnapshot
{
    /// <summary>
    /// Gets the partition key of the circuit breaker.
    /// </summary>
    public required string Key { get; init; }

    /// <summary>
    /// Gets the current circuit breaker state.
    /// </summary>
    public VKCircuitState State { get; init; }

    /// <summary>
    /// Gets the UTC timestamp until which the circuit remains in cooldown, if open.
    /// </summary>
    public DateTimeOffset? CooldownUntil { get; init; }

    /// <summary>
    /// Gets the remaining cooldown duration, or <see cref="TimeSpan.Zero"/> if not in active cooldown.
    /// </summary>
    public TimeSpan RemainingCooldown { get; init; }

    /// <summary>
    /// Gets the number of consecutive failures observed since the last success or reset.
    /// </summary>
    public int ConsecutiveFailures { get; init; }

    /// <summary>
    /// Gets the failure ratio (0.0 to 1.0) within the current sampling window.
    /// </summary>
    public double FailureRate { get; init; }

    /// <summary>
    /// Gets the slow-call ratio (0.0 to 1.0) within the current sampling window.
    /// </summary>
    public double SlowCallRate { get; init; }

    /// <summary>
    /// Gets the number of half-open trial calls currently in flight.
    /// </summary>
    public int HalfOpenTrialsInFlight { get; init; }

    /// <summary>
    /// Gets the reason recorded for the most recent failure, if any.
    /// </summary>
    public string? LastFailureReason { get; init; }

    /// <summary>
    /// Gets the reason recorded when the circuit was manually isolated, if any.
    /// </summary>
    public string? IsolatedReason { get; init; }
}
