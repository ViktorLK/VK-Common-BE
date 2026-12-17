using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.EfferentAudio.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.EfferentAudio.Internal;

internal sealed class EfferentAudioPipelineStage : IVKPsychePipelineStage
{
    private readonly IVKEfferentAudioService _audioService;
    private readonly VKEfferentAudioOptions _options;
    private readonly ILogger<EfferentAudioPipelineStage> _logger;

    public bool IsActive => _options.Enabled;

    public VKPipelineSchedule Schedule => new(500, false, null, VKPipelinePhase.After);

    public EfferentAudioPipelineStage(
        IVKEfferentAudioService audioService,
        VKEfferentAudioOptions options,
        ILogger<EfferentAudioPipelineStage> logger)
    {
        _audioService = VKGuard.NotNull(audioService);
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

        var text = context.ResponseBuilder.ChatResponse.Message.Content;
        if (string.IsNullOrWhiteSpace(text))
        {
            return VKResult.Success();
        }

        var ttsResult = await _audioService.SynthesizeAsync(text, cancellationToken).ConfigureAwait(false);
        if (ttsResult.IsFailure)
        {
            EfferentAudioDiagnostics.SynthesisFailed(_logger, ttsResult.FirstError.Code);
            return VKResult.Success(); // Non-blocking
        }

        context.SetState<Stream>(ttsResult.Value);
        return VKResult.Success();
    }
}
