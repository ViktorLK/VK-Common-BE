using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.AfferentGuardrails.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentGuardrails.Internal;

internal sealed class AfferentGuardrailsPipelineStage : IVKPsychePipelineStage
{
    private readonly IVKIngressGuardrail _guardrail;
    private readonly VKAfferentGuardrailsOptions _options;
    private readonly ILogger<AfferentGuardrailsPipelineStage> _logger;

    public bool IsActive => _options.Enabled;

    public VKPipelineSchedule Schedule => new(100, false, null, VKPipelinePhase.Before); // Executes first for safety

    public AfferentGuardrailsPipelineStage(
        IVKIngressGuardrail guardrail,
        VKAfferentGuardrailsOptions options,
        ILogger<AfferentGuardrailsPipelineStage> logger)
    {
        _guardrail = VKGuard.NotNull(guardrail);
        _options = VKGuard.NotNull(options);
        _logger = VKGuard.NotNull(logger);
    }

    public async Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        var effectiveInput = !string.IsNullOrWhiteSpace(context.Request.UserInput)
            ? context.Request.UserInput
            : context.State<VKAfferentAudioTranscript>()?.Text;

        if (string.IsNullOrWhiteSpace(effectiveInput))
        {
            return VKResult.Success();
        }

        var safetyResult = await _guardrail.ValidateSafetyAsync(effectiveInput, cancellationToken).ConfigureAwait(false);
        if (safetyResult.IsFailure)
        {
            return VKResult.Failure(safetyResult.FirstError);
        }

        if (safetyResult.Value != effectiveInput)
        {
            AfferentGuardrailsDiagnostics.UserInputModified(_logger);
            context.SetState<string>(safetyResult.Value);
            context.SetUserInput(safetyResult.Value);
        }

        return VKResult.Success();
    }
}
