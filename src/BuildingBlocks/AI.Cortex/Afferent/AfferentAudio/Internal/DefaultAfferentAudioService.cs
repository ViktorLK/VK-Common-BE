using System.IO;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentAudio.Internal;

internal sealed class DefaultAfferentAudioService : IVKAfferentAudioService
{
    private readonly IVKTranscriptionEngine _transcriptionEngine;

    public DefaultAfferentAudioService(IVKTranscriptionEngine transcriptionEngine)
    {
        _transcriptionEngine = VKGuard.NotNull(transcriptionEngine);
    }

    public async Task<VKResult<string>> TranscribeAsync(Stream audioStream, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(audioStream);

        var result = await _transcriptionEngine.TranscribeAsync(audioStream, null, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return VKResult.Failure<string>(AfferentAudioErrors.TranscriptionFailed);
        }

        return VKResult.Success(result.Value);
    }
}
