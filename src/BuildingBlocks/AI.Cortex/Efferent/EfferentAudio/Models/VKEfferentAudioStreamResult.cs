using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Represents a live, caller-owned audio stream returned by <see cref="IVKEfferentAudioService.SynthesizeStreamAsync"/>.
/// Disposing this result releases the underlying <see cref="AudioStream"/> and any upstream HTTP response resources.
/// </summary>
public sealed class VKEfferentAudioStreamResult : IAsyncDisposable, IDisposable
{
    /// <summary>
    /// Gets the live audio stream.
    /// </summary>
    public required Stream AudioStream { get; init; }

    /// <summary>
    /// Gets the MIME content type of the audio stream (for example, <c>audio/wav</c> or <c>audio/mpeg</c>).
    /// </summary>
    public string ContentType { get; init; } = "audio/wav";

    /// <summary>
    /// Gets the voice identifier used for synthesis, if known.
    /// </summary>
    public string? Voice { get; init; }

    /// <summary>
    /// Gets the total number of synthesized characters.
    /// </summary>
    public int CharacterCount { get; init; }

    /// <summary>
    /// Gets any additional provider metadata associated with the synthesis request.
    /// </summary>
    public IReadOnlyDictionary<string, object> Metadata { get; init; } = new Dictionary<string, object>();

    /// <inheritdoc />
    public void Dispose() => AudioStream.Dispose();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => AudioStream.DisposeAsync();
}
