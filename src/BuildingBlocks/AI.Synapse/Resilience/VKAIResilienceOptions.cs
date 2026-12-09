using System;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse;

/// <summary>
/// Configuration options for AI resilience, provider failover, and rate-limit retry policies.
/// Follows [AP.01], [BB.05].
/// </summary>
[VKOptions]
public sealed partial record VKAIResilienceOptions : IVKBlockOptions
{
    /// <summary>
    /// Gets or sets the cooldown duration before attempting to retry an open circuit for a provider.
    /// </summary>
    public TimeSpan ProviderCooldown { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets the minimum failure throughput threshold before the connection circuit breaker opens.
    /// </summary>
    public int CircuitBreakerFailureThreshold { get; init; } = 3;

    /// <summary>
    /// Gets or sets the optional time-to-first-token (or non-streaming duration) threshold above which
    /// a call is classified as slow by the circuit breaker. Set to <see langword="null"/> to disable slow-call tripping.
    /// </summary>
    public TimeSpan? SlowTtftThreshold { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Gets or sets the minimum throughput required before slow-call rate tripping is evaluated.
    /// </summary>
    public int SlowCallMinimumThroughput { get; init; } = 20;
}
