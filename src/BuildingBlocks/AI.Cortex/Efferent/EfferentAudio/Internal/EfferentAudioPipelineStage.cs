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

    public VKPipelineSchedule Schedule => VKCortexPipelineScheduler.After.EfferentAudio;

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

        // Respect CTX-10: skip synthesis side-effects in weave-only or sandbox turns.
        if (context.Request.WeaveOnly || context.IsSandbox)
        {
            return VKResult.Success();
        }

        var args = context.Args<VKEfferentAudioArgs>();
        if (args?.Enabled == false)
        {
            return VKResult.Success();
        }

        var text = context.ResponseBuilder.ChatResponse?.Message?.Content;
        if (string.IsNullOrWhiteSpace(text))
        {
            return VKResult.Success();
        }

        var ttsResult = await _audioService.SynthesizeDetailedAsync(text, args, cancellationToken).ConfigureAwait(false);
        if (ttsResult.IsFailure)
        {
            EfferentAudioDiagnostics.SynthesisFailed(_logger, ttsResult.FirstError.Code);
            return VKResult.Success(); // Non-blocking: preserve text response
        }

        context.SetState(ttsResult.Value);
        context.ResponseBuilder.Metadata[VKEfferentAudioConstants.AudioOutputMetadataKey] = ttsResult.Value;
        return VKResult.Success();
    }
}
