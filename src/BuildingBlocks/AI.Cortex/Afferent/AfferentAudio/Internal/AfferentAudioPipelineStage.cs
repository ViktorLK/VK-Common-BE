using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentAudio.Internal;

internal sealed class AfferentAudioPipelineStage : IVKPsychePipelineStage
{
    private readonly IVKAfferentAudioService _audioService;
    private readonly VKAfferentAudioOptions _options;
    private readonly ILogger<AfferentAudioPipelineStage> _logger;

    public bool IsActive => _options.Enabled;

    public VKPipelineSchedule Schedule => VKCortexPipelineScheduler.Before.AfferentAudio;

    public AfferentAudioPipelineStage(
        IVKAfferentAudioService audioService,
        VKAfferentAudioOptions options,
        ILogger<AfferentAudioPipelineStage> logger)
    {
        _audioService = VKGuard.NotNull(audioService);
        _options = VKGuard.NotNull(options);
        _logger = VKGuard.NotNull(logger);
    }

    public async Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        if (context.State<VKAfferentAudioTranscript>() is not null)
        {
            return VKResult.Success();
        }

        var audioInput = context.Args<VKAfferentAudioInput>() ?? context.State<VKAfferentAudioInput>();
        if (audioInput is null)
        {
            var legacyStream = context.State<Stream>();
            if (legacyStream is null)
            {
                return VKResult.Success();
            }

            audioInput = new VKAfferentAudioInput
            {
                AudioStream = legacyStream,
                Args = context.Args<VKAfferentAudioArgs>()
            };
        }

        var result = await _audioService.TranscribeDetailedAsync(audioInput, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return VKResult.Failure(result.Errors);
        }

        context.SetState(result.Value);
        if (string.IsNullOrWhiteSpace(context.EffectiveUserInput) && !string.IsNullOrWhiteSpace(result.Value.Text))
        {
            context.SetUserInput(result.Value.Text);
        }

        context.ResponseBuilder.Metadata[VKAfferentAudioConstants.TranscriptMetadataKey] = result.Value;
        return VKResult.Success();
    }
}
