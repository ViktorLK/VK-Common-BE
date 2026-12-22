using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Defines the Efferent Audio (Text-to-Speech) egress synthesis service contract.
/// </summary>
public interface IVKEfferentAudioService
{
    /// <summary>
    /// Synthesizes text into an audio stream using configured default options.
    /// </summary>
    Task<VKResult<Stream>> SynthesizeAsync(string text, CancellationToken cancellationToken = default);

    /// <summary>
    /// Synthesizes text into a strongly-typed <see cref="VKEfferentAudioOutput"/> with per-request
    /// voice/speed/style overrides, speech text normalization, and automatic long-text sentence chunking.
    /// </summary>
    Task<VKResult<VKEfferentAudioOutput>> SynthesizeDetailedAsync(
        string text,
        VKEfferentAudioArgs? args = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Synthesizes text and returns a live, caller-owned <see cref="VKEfferentAudioStreamResult"/>
    /// without buffering the entire audio payload in memory when the underlying speech engine supports streaming.
    /// Non-streaming providers smoothly fall back to a buffered <see cref="MemoryStream"/>.
    /// </summary>
    async Task<VKResult<VKEfferentAudioStreamResult>> SynthesizeStreamAsync(
        string text,
        VKEfferentAudioArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        var detailed = await SynthesizeDetailedAsync(text, args, cancellationToken).ConfigureAwait(false);
#pragma warning disable CA2000 // Ownership of VKEfferentAudioStreamResult is transferred to the caller
        return detailed.IsFailure
            ? VKResult.Failure<VKEfferentAudioStreamResult>(detailed.Errors)
            : VKResult.Success(new VKEfferentAudioStreamResult
            {
                AudioStream = detailed.Value.CreateStream(),
                ContentType = detailed.Value.ContentType,
                Voice = detailed.Value.Voice,
                CharacterCount = detailed.Value.CharacterCount,
                Metadata = detailed.Value.Metadata
            });
#pragma warning restore CA2000
    }

    /// <summary>
    /// Incrementally buffers streaming LLM text deltas into speakable sentences and yields
    /// low-latency audio chunks as soon as each sentence is ready. Supports immediate cancellation (barge-in).
    /// </summary>
    IAsyncEnumerable<VKResult<VKEfferentAudioChunk>> StreamSynthesizeAsync(
        IAsyncEnumerable<string> textDeltas,
        VKEfferentAudioArgs? args = null,
        CancellationToken cancellationToken = default);
}
