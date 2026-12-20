using System;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Exception thrown when an operation is rejected or aborted due to exceeding its timeout budget.
/// Follows [AP.01], [CS.01].
/// </summary>
public sealed class VKTimeoutRejectedException : VKResilienceRejectedException
{
    /// <summary>
    /// Gets the configured timeout duration that was exceeded.
    /// </summary>
    public TimeSpan Timeout { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="VKTimeoutRejectedException"/> class with a timeout duration.
    /// </summary>
    public VKTimeoutRejectedException(
        TimeSpan timeout,
        VKError? error = null,
        Exception? innerException = null)
        : base(
            error ?? VKResilienceErrors.CreateTimeout(timeout.TotalMilliseconds),
            statusCode: 504,
            innerException: innerException)
    {
        Timeout = timeout;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="VKTimeoutRejectedException"/> class.
    /// </summary>
    public VKTimeoutRejectedException(
        VKError? error = null,
        Exception? innerException = null)
        : this(TimeSpan.Zero, error ?? VKResilienceErrors.Timeout, innerException)
    {
    }
}
