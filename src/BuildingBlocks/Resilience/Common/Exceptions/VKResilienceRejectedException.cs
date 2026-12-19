using System;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Base exception thrown when a resilience strategy rejects or aborts an operation.
/// Follows [AP.01], [CS.01].
/// </summary>
public class VKResilienceRejectedException : VKBaseException
{
    /// <summary>
    /// Gets the structured resilience error associated with this rejection.
    /// </summary>
    public VKError Error { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="VKResilienceRejectedException"/> class.
    /// </summary>
    public VKResilienceRejectedException(
        VKError error,
        int statusCode = 503,
        Exception? innerException = null)
        : base(
            VKGuard.NotNull(error).Code,
            error.Description,
            statusCode: statusCode,
            isPublic: false,
            innerException: innerException)
    {
        Error = error;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="VKResilienceRejectedException"/> class with a message.
    /// </summary>
    public VKResilienceRejectedException(
        string message,
        Exception? innerException = null)
        : this(
            VKResilienceErrors.CreateExecutionFailed(VKGuard.NotNullOrWhiteSpace(message)),
            statusCode: 503,
            innerException: innerException)
    {
    }
}
