using System;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Exception thrown when an operation is rejected because the bulkhead concurrency capacity and queue are full.
/// Follows [AP.01], [CS.01].
/// </summary>
public sealed class VKBulkheadRejectedException : VKResilienceRejectedException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="VKBulkheadRejectedException"/> class.
    /// </summary>
    public VKBulkheadRejectedException(
        VKError? error = null,
        Exception? innerException = null)
        : base(
            error ?? VKResilienceErrors.BulkheadExceeded,
            statusCode: 503,
            innerException: innerException)
    {
    }
}
