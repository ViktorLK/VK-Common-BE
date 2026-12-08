using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Common.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.ComplianceErasure.Internal;

/// <summary>
/// Default coordinator executing idempotent compliance erasure across all registered <see cref="IVKComplianceErasureHandler"/> stores (CTX-07).
/// Follows [AP.01], [CS.01], [CS.03], [CS.06], [OR.01], [OR.02].
/// </summary>
internal sealed class DefaultCrossStoreErasureCoordinator : IVKCrossStoreErasureCoordinator
{
    private readonly IVKComplianceErasureHandler[] _handlers;
    private readonly VKComplianceErasureOptions _options;
    private readonly IVKGuidGenerator _guidGenerator;
    private readonly ILogger<DefaultCrossStoreErasureCoordinator> _logger;

    public DefaultCrossStoreErasureCoordinator(
        IEnumerable<IVKComplianceErasureHandler> handlers,
        VKComplianceErasureOptions options,
        IVKGuidGenerator guidGenerator,
        ILogger<DefaultCrossStoreErasureCoordinator> logger)
    {
        _handlers = VKGuard.NotNull(handlers).ToArray();
        _options = VKGuard.NotNull(options);
        _guidGenerator = VKGuard.NotNull(guidGenerator);
        _logger = VKGuard.NotNull(logger);
    }

    /// <inheritdoc />
    public async Task<VKResult> EraseAsync(
        VKComplianceErasureRequest request,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var traceId = !string.IsNullOrWhiteSpace(request.TraceId)
            ? request.TraceId
            : _guidGenerator.Create().ToString("N"); // [CS.06]

        _logger.ComplianceErasureStarted(_handlers.Length, traceId);

        var hasFailures = false;
        foreach (var handler in _handlers)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var storeName = string.IsNullOrWhiteSpace(handler.StoreName)
                ? handler.GetType().Name
                : handler.StoreName;

            try
            {
                var result = await handler.EraseAsync(request, cancellationToken).ConfigureAwait(false);
                if (result.IsFailure)
                {
                    hasFailures = true;
                    _logger.ComplianceErasureStoreFailed(storeName, traceId, result.FirstError.Description);

                    if (!_options.ContinueOnStoreFailure)
                    {
                        return VKResult.Failure(VKCortexErrors.ErasureIncomplete);
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                hasFailures = true;
                _logger.ComplianceErasureStoreFailed(storeName, traceId, ex.Message);

                if (!_options.ContinueOnStoreFailure)
                {
                    return VKResult.Failure(VKCortexErrors.ErasureIncomplete);
                }
            }
        }

        if (hasFailures)
        {
            return VKResult.Failure(VKCortexErrors.ErasureIncomplete);
        }

        _logger.ComplianceErasureCompleted(_handlers.Length, traceId);
        return VKResult.Success();
    }
}
