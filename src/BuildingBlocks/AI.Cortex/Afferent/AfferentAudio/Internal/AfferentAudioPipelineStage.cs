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

    public VKPipelineSchedule Schedule => new(500, false, null, VKPipelinePhase.Before);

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

        var audioStream = context.State<Stream>();
        if (audioStream is null)
        {
            return VKResult.Success();
        }

        var result = await _audioService.TranscribeAsync(audioStream, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return VKResult.Failure(result.FirstError);
        }

        context.SetState<string>(result.Value);
        return VKResult.Success();
    }
}
