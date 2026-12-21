using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentText.Internal;

internal sealed class AfferentTextPipelineStage : IVKPsychePipelineStage
{
    private readonly IVKTextSplitter _textSplitter;
    private readonly VKAfferentTextOptions _options;
    private readonly ILogger<AfferentTextPipelineStage> _logger;

    public bool IsActive => _options.Enabled;

    public VKPipelineSchedule Schedule => new(300, false, null, VKPipelinePhase.Before);

    public AfferentTextPipelineStage(
        IVKTextSplitter textSplitter,
        VKAfferentTextOptions options,
        ILogger<AfferentTextPipelineStage> logger)
    {
        _textSplitter = VKGuard.NotNull(textSplitter);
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

        var splitResult = await _textSplitter.SplitTextAsync(effectiveInput, cancellationToken).ConfigureAwait(false);
        if (splitResult.IsFailure)
        {
            return VKResult.Failure(splitResult.FirstError);
        }

        context.SetState<IReadOnlyList<string>>(splitResult.Value);
        return VKResult.Success();
    }
}
