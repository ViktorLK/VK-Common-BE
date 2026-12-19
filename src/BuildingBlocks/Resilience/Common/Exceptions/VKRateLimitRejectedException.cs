using System;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Exception thrown when an operation is rejected because the rate limit was exceeded.
/// Follows [AP.01], [CS.01].
/// </summary>
public sealed class VKRateLimitRejectedException : VKResilienceRejectedException
{
    /// <summary>
    /// Gets the suggested duration to wait before retrying, if available.
    /// </summary>
    public TimeSpan? RetryAfter { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="VKRateLimitRejectedException"/> class.
    /// </summary>
    public VKRateLimitRejectedException(
        TimeSpan? retryAfter = null,
        VKError? error = null,
        Exception? innerException = null)
        : base(
            error ?? VKResilienceErrors.CreateRateLimitExceeded(retryAfter?.TotalMilliseconds),
            statusCode: 429,
            innerException: innerException)
    {
        RetryAfter = retryAfter;
    }
}
