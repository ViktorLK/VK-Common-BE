using System;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Exception thrown when an operation is rejected because the circuit breaker is open or isolated.
/// Follows [AP.01], [CS.01].
/// </summary>
public sealed class VKCircuitBrokenException : VKResilienceRejectedException
{
    /// <summary>
    /// Gets the state of the circuit breaker when the rejection occurred.
    /// </summary>
    public VKCircuitState State { get; }

    /// <summary>
    /// Gets the timestamp until which the circuit breaker remains in cooldown, if known.
    /// </summary>
    public DateTimeOffset? CooldownUntil { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="VKCircuitBrokenException"/> class.
    /// </summary>
    public VKCircuitBrokenException(
        VKCircuitState state = VKCircuitState.Open,
        DateTimeOffset? cooldownUntil = null,
        VKError? error = null,
        Exception? innerException = null)
        : base(
            error ?? VKResilienceErrors.CircuitBreakerOpen,
            statusCode: 503,
            innerException: innerException)
    {
        State = state;
        CooldownUntil = cooldownUntil;
    }
}
