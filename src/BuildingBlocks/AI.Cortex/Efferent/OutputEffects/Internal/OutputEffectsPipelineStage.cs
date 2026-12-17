using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.OutputEffects.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.OutputEffects.Internal;

internal sealed class OutputEffectsPipelineStage : IVKPsychePipelineStage
{
    private readonly IVKOutputEffectDispatcher _dispatcher;
    private readonly VKOutputEffectsOptions _options;
    private readonly ILogger<OutputEffectsPipelineStage> _logger;

    public bool IsActive => _options.Enabled;

    public VKPipelineSchedule Schedule => new(400, false, null, VKPipelinePhase.After);

    public OutputEffectsPipelineStage(
        IVKOutputEffectDispatcher dispatcher,
        VKOutputEffectsOptions options,
        ILogger<OutputEffectsPipelineStage> logger)
    {
        _dispatcher = VKGuard.NotNull(dispatcher);
        _options = VKGuard.NotNull(options);
        _logger = VKGuard.NotNull(logger);
    }

    public async Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        if (_options.SkipOnWeaveOrSandbox && (context.IsWeaveOnly || context.IsSandbox))
        {
            OutputEffectsDiagnostics.SkippedInNonMutatingMode(_logger);
            return VKResult.Success();
        }

        if (!context.ResponseBuilder.Metadata.TryGetValue(VKAIConstants.StructuredModelMetadataKey, out object? rawPayload) ||
            rawPayload is null)
        {
            return VKResult.Success();
        }

        object? structuredModel = rawPayload is IVKStructuredModelEnvelope envelope
            ? envelope.RawModel
            : rawPayload;

        if (structuredModel is null)
        {
            return VKResult.Success();
        }

        var metadata = new ReadOnlyDictionary<string, object>(
            new Dictionary<string, object>(context.ResponseBuilder.Metadata, StringComparer.Ordinal));

        var effectContext = new VKOutputEffectContext(
            context.Request.SessionId,
            context.CorrelationId,
            context.Args<VKChatArgs>()?.TurnId,
            metadata);

        return await _dispatcher.DispatchAsync(structuredModel, effectContext, cancellationToken).ConfigureAwait(false);
    }
}
