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
    /// Incrementally buffers streaming LLM text deltas into speakable sentences and yields
    /// low-latency audio chunks as soon as each sentence is ready. Supports immediate cancellation (barge-in).
    /// </summary>
    IAsyncEnumerable<VKResult<VKEfferentAudioChunk>> StreamSynthesizeAsync(
        IAsyncEnumerable<string> textDeltas,
        VKEfferentAudioArgs? args = null,
        CancellationToken cancellationToken = default);
}
