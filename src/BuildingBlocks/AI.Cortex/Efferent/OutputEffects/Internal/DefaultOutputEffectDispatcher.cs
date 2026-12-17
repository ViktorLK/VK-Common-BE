using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.OutputEffects.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.OutputEffects.Internal;

internal sealed class DefaultOutputEffectDispatcher : IVKOutputEffectDispatcher
{
    private readonly IEnumerable<IVKOutputEffectHandler> _handlers;
    private readonly VKOutputEffectsOptions _options;
    private readonly ILogger<DefaultOutputEffectDispatcher> _logger;

    public DefaultOutputEffectDispatcher(
        IEnumerable<IVKOutputEffectHandler> handlers,
        VKOutputEffectsOptions options,
        ILogger<DefaultOutputEffectDispatcher> logger)
    {
        _handlers = VKGuard.NotNull(handlers);
        _options = VKGuard.NotNull(options);
        _logger = VKGuard.NotNull(logger);
    }

    public async Task<VKResult> DispatchAsync(
        object structuredModel,
        VKOutputEffectContext effectContext,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(structuredModel);
        VKGuard.NotNull(effectContext);

        int handledCount = 0;
        VKError? firstFailure = null;
        string modelTypeName = structuredModel.GetType().Name;

        foreach (var handler in _handlers)
        {
            if (!handler.CanHandle(structuredModel))
            {
                continue;
            }

            handledCount++;
            var result = await handler.HandleAsync(structuredModel, effectContext, cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
            {
                OutputEffectsDiagnostics.HandlerFailed(_logger, handler.GetType().Name, result.FirstError.Code);
                if (_options.StopOnFirstError)
                {
                    return result;
                }

                firstFailure ??= result.FirstError;
            }
        }

        if (firstFailure is not null)
        {
            return VKResult.Failure(firstFailure);
        }

        if (handledCount > 0)
        {
            OutputEffectsDiagnostics.EffectsDispatched(_logger, modelTypeName, handledCount);
        }

        return VKResult.Success();
    }
}
