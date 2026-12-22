using System;
using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Metadata keys used by Afferent Audio pipeline stages.
/// </summary>
public static class VKAfferentAudioConstants
{
    /// <summary>
    /// Response metadata key storing the resolved <see cref="VKAfferentAudioTranscript"/>.
    /// </summary>
    public const string TranscriptMetadataKey = "VKAfferentAudioTranscript";
}

/// <summary>
/// Strongly-typed Speech-to-Text transcript produced by Afferent Audio processing.
/// </summary>
public sealed record VKAfferentAudioTranscript
{
    /// <summary>
    /// Gets the normalized transcribed text.
    /// </summary>
    public required string Text { get; init; }

    /// <summary>
    /// Gets the detected or configured language code, if available.
    /// </summary>
    public string? Language { get; init; }

    /// <summary>
    /// Gets the timestamped transcription segments, if requested and supported by the provider.
    /// </summary>
    public IReadOnlyList<VKTranscriptionSegment> Segments { get; init; } = [];

    /// <summary>
    /// Gets the audio duration reported by the transcription provider.
    /// </summary>
    public TimeSpan Duration { get; init; }

    /// <summary>
    /// Gets a value indicating whether the transcript contains no meaningful text.
    /// </summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(Text);
}
