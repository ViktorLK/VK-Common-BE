using System;
using System.Collections.Generic;
using System.IO;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Metadata keys used by Efferent Audio pipeline stages.
/// </summary>
public static class VKEfferentAudioConstants
{
    /// <summary>
    /// Response metadata key storing the synthesized <see cref="VKEfferentAudioOutput"/>.
    /// </summary>
    public const string AudioOutputMetadataKey = "VKEfferentAudioOutput";
}

/// <summary>
/// Strongly-typed synthesized audio payload produced by Efferent Audio processing.
/// Owns immutable audio bytes so callers can safely read or stream without lifetime leaks.
/// </summary>
public sealed record VKEfferentAudioOutput
{
    /// <summary>
    /// Gets the synthesized audio bytes.
    /// </summary>
    public required ReadOnlyMemory<byte> AudioData { get; init; }

    /// <summary>
    /// Gets the MIME content type of the synthesized audio (e.g., "audio/mpeg", "audio/wav").
    /// </summary>
    public required string ContentType { get; init; }

    /// <summary>
    /// Gets the voice identifier used to synthesize this audio.
    /// </summary>
    public required string Voice { get; init; }

    /// <summary>
    /// Gets the normalized character count synthesized.
    /// </summary>
    public int CharacterCount { get; init; }

    /// <summary>
    /// Gets provider and pipeline metadata for the synthesis operation.
    /// </summary>
    public IReadOnlyDictionary<string, object> Metadata { get; init; } = new Dictionary<string, object>();

    /// <summary>
    /// Creates a read-only <see cref="Stream"/> over <see cref="AudioData"/>.
    /// </summary>
    public Stream CreateStream() => new MemoryStream(AudioData.ToArray(), writable: false);
}
