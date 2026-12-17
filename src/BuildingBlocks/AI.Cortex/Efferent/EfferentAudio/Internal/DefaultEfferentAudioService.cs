using System.IO;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.EfferentAudio.Internal;

internal sealed class DefaultEfferentAudioService : IVKEfferentAudioService
{
    private readonly IVKSpeechEngine _speechEngine;

    public DefaultEfferentAudioService(IVKSpeechEngine speechEngine)
    {
        _speechEngine = VKGuard.NotNull(speechEngine);
    }

    public async Task<VKResult<Stream>> SynthesizeAsync(string text, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(text);

        var result = await _speechEngine.GenerateSpeechAsync(text, null, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return VKResult.Failure<Stream>(result.FirstError);
        }

        return VKResult.Success(result.Value.Stream);
    }
}
