using System.IO;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Strongly-typed audio ingress payload attached to a Cortex/Psyche turn for Speech-to-Text transcription.
/// </summary>
public sealed record VKAfferentAudioInput
{
    /// <summary>
    /// Gets the readable audio stream to transcribe.
    /// </summary>
    public required Stream AudioStream { get; init; }

    /// <summary>
    /// Gets the MIME content type of the audio payload (e.g., "audio/wav", "audio/webm", "audio/mpeg").
    /// </summary>
    public string ContentType { get; init; } = "audio/wav";

    /// <summary>
    /// Gets the optional source file name hint for format detection.
    /// </summary>
    public string? FileName { get; init; }

    /// <summary>
    /// Gets the optional known audio duration in seconds for pre-flight limit enforcement.
    /// </summary>
    public double? DurationSeconds { get; init; }

    /// <summary>
    /// Gets optional per-request transcription overrides.
    /// </summary>
    public VKAfferentAudioArgs? Args { get; init; }
}
