using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.EfferentGuardrails.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.EfferentGuardrails.Internal;

internal sealed class EfferentGuardrailsPipelineStage : IVKPsychePipelineStage
{
    private readonly IVKEgressGuardrail _outputGuardrail;
    private readonly VKEfferentGuardrailsOptions _options;
    private readonly ILogger<EfferentGuardrailsPipelineStage> _logger;

    public bool IsActive => _options.Enabled;

    public VKPipelineSchedule Schedule => new(100, false, null, VKPipelinePhase.After);

    public EfferentGuardrailsPipelineStage(
        IVKEgressGuardrail outputGuardrail,
        VKEfferentGuardrailsOptions options,
        ILogger<EfferentGuardrailsPipelineStage> logger)
    {
        _outputGuardrail = VKGuard.NotNull(outputGuardrail);
        _options = VKGuard.NotNull(options);
        _logger = VKGuard.NotNull(logger);
    }

    public async Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        if (context.ResponseBuilder.ChatResponse?.Message is null)
        {
            return VKResult.Success();
        }

        var rawContent = context.ResponseBuilder.ChatResponse.Message.Content;
        if (string.IsNullOrWhiteSpace(rawContent))
        {
            return VKResult.Success();
        }

        var safetyResult = await _outputGuardrail.ValidateOutputSafetyAsync(rawContent, cancellationToken).ConfigureAwait(false);
        if (safetyResult.IsFailure)
        {
            return VKResult.Failure(safetyResult.FirstError);
        }

        if (safetyResult.Value != rawContent)
        {
            EfferentGuardrailsDiagnostics.ResponseContentModified(_logger);
            var originalMsg = context.ResponseBuilder.ChatResponse.Message;
            var updatedMsg = originalMsg with { Content = safetyResult.Value };
            context.ResponseBuilder.ChatResponse = context.ResponseBuilder.ChatResponse with { Message = updatedMsg };
        }

        return VKResult.Success();
    }
}
