using System;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Configuration options for the retry feature slice.
/// </summary>
[VKOptions]
public sealed partial record VKRetryOptions : IVKBlockOptions
{
    /// <summary>
    /// Gets the maximum number of retry attempts.
    /// </summary>
    public int MaxRetries { get; init; } = 3;

    /// <summary>
    /// Gets the initial delay between retry attempts.
    /// </summary>
    public TimeSpan InitialDelay { get; init; } = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Gets the maximum delay between retry attempts.
    /// </summary>
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets the backoff exponent multiplier.
    /// </summary>
    public double BackoffMultiplier { get; init; } = 2.0;

    /// <summary>
    /// Gets whether jitter should be applied to the backoff delay.
    /// </summary>
    public bool UseJitter { get; init; } = true;

    /// <summary>
    /// Gets the backoff strategy used to compute delays between retry attempts.
    /// </summary>
    public VKRetryBackoffType BackoffType { get; init; } = VKRetryBackoffType.Exponential;

    /// <summary>
    /// Gets the maximum ratio of retries to total requests permitted by the retry budget.
    /// </summary>
    public double RetryBudgetRatio { get; init; } = 0.2;

    /// <summary>
    /// Gets the minimum number of retry permits allowed per second regardless of request volume.
    /// </summary>
    public int MinRetriesPerSecond { get; init; } = 3;

    /// <summary>
    /// Gets whether the retry budget guard is enabled by default for retry executions.
    /// </summary>
    public bool EnableRetryBudget { get; init; } = false;

    /// <summary>
    /// Gets whether permanent client/domain errors (Validation, Unauthorized, Forbidden, NotFound, Conflict)
    /// should be skipped automatically when no custom retry predicate is supplied.
    /// </summary>
    public bool SkipPermanentErrors { get; init; } = false;
}
