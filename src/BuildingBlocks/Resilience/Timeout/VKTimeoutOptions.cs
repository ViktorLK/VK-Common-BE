using System;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Configuration options for the timeout feature slice.
/// </summary>
[VKOptions]
public sealed partial record VKTimeoutOptions : IVKBlockOptions
{
    /// <summary>
    /// Gets the timeout duration for operations.
    /// </summary>
    public TimeSpan Duration { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets the optional total timeout across all retry attempts in a pipeline.
    /// </summary>
    public TimeSpan? TotalTimeout { get; init; }

    /// <summary>
    /// Gets the optional per-attempt timeout duration.
    /// </summary>
    public TimeSpan? AttemptTimeout { get; init; }
}
