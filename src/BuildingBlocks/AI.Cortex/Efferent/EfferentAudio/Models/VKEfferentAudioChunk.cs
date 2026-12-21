namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Represents a single incremental audio chunk emitted by streaming sentence-buffered TTS synthesis.
/// </summary>
public sealed record VKEfferentAudioChunk
{
    /// <summary>
    /// Gets the raw audio bytes for this chunk.
    /// </summary>
    public required byte[] AudioBytes { get; init; }

    /// <summary>
    /// Gets the MIME content type of the audio stream.
    /// </summary>
    public required string ContentType { get; init; }

    /// <summary>
    /// Gets the zero-based global sequence index of this audio chunk across the turn.
    /// </summary>
    public int SequenceIndex { get; init; }

    /// <summary>
    /// Gets the zero-based sentence index that produced this chunk.
    /// </summary>
    public int SentenceIndex { get; init; }

    /// <summary>
    /// Gets a value indicating whether this is the last chunk for the current sentence.
    /// </summary>
    public bool IsSentenceFinal { get; init; }

    /// <summary>
    /// Gets a value indicating whether this is the final audio chunk of the entire stream.
    /// </summary>
    public bool IsFinal { get; init; }
}
