#pragma warning disable MEAI001

using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;

namespace VK.Blocks.AI.MEAI;

/// <summary>
/// Represents a live, caller-owned audio stream returned by a streaming text-to-speech client.
/// Disposing <see cref="AudioStream"/> releases any underlying network response or connection resources.
/// </summary>
public sealed record VKStreamingSpeechResponse
{
    /// <summary>
    /// Gets the live audio stream. The caller is responsible for disposing this stream.
    /// </summary>
    public required Stream AudioStream { get; init; }

    /// <summary>
    /// Gets the MIME media type of the audio stream (for example, <c>audio/wav</c>).
    /// </summary>
    public required string MediaType { get; init; }

    /// <summary>
    /// Gets the resolved model or voice profile identifier, if available.
    /// </summary>
    public string? ModelId { get; init; }

    /// <summary>
    /// Gets the provider response identifier, if available.
    /// </summary>
    public string? ResponseId { get; init; }
}

/// <summary>
/// Optional streaming capability implemented by <see cref="ITextToSpeechClient"/> providers
/// that support progressive HTTP audio streaming without buffering the complete payload in memory.
/// </summary>
public interface IVKStreamingSpeechClient
{
    /// <summary>
    /// Gets a value indicating whether this client (or its underlying inner client) supports true streaming synthesis.
    /// </summary>
    bool SupportsStreaming { get; }

    /// <summary>
    /// Starts synthesizing <paramref name="text"/> and returns a live audio stream as soon as response headers arrive.
    /// </summary>
    /// <param name="text">The text to synthesize.</param>
    /// <param name="options">Optional text-to-speech synthesis options.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="VKStreamingSpeechResponse"/> owning the live audio stream.</returns>
    Task<VKStreamingSpeechResponse> SynthesizeStreamAsync(
        string text,
        TextToSpeechOptions? options = null,
        CancellationToken cancellationToken = default);
}
