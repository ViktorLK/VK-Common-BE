using System.IO;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Defines the Afferent Audio (Speech-to-Text) ingress service contract.
/// </summary>
public interface IVKAfferentAudioService
{
    /// <summary>
    /// Transcribes an audio stream into plain text using configured default options.
    /// </summary>
    Task<VKResult<string>> TranscribeAsync(Stream audioStream, CancellationToken cancellationToken = default);

    /// <summary>
    /// Transcribes a strongly-typed audio input with per-request overrides, pre-flight guards,
    /// and detailed segment/language metadata.
    /// </summary>
    Task<VKResult<VKAfferentAudioTranscript>> TranscribeDetailedAsync(
        VKAfferentAudioInput input,
        CancellationToken cancellationToken = default);
}
