using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Configuration options for Afferent Audio (Speech-to-Text) ingress processing.
/// Supports explicit per-request overrides via generated <see cref="VKAfferentAudioArgs"/>.
/// </summary>
[VKOptions(ArgsMode = VKArgsGenerationMode.Explicit, GenerateMerge = true)]
public sealed partial record VKAfferentAudioOptions : IVKToggleableBlockOptions
{
    /// <summary>
    /// Gets a value indicating whether Afferent Audio processing is enabled.
    /// </summary>
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Gets the default ISO language code (e.g., "ja", "zh", "en") for transcription.
    /// </summary>
    [VKRequestOverride]
    public string DefaultLanguage { get; init; } = "ja";

    /// <summary>
    /// Gets a value indicating whether segment-level timestamps should be requested.
    /// </summary>
    [VKRequestOverride]
    public bool EnableTimestamps { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether speaker diarization should be requested.
    /// </summary>
    [VKRequestOverride]
    public bool EnableDiarization { get; init; } = false;

    /// <summary>
    /// Gets a value indicating whether the audio should be translated to English during transcription.
    /// </summary>
    [VKRequestOverride]
    public bool Translate { get; init; } = false;

    /// <summary>
    /// Gets the optional sampling temperature override for transcription decoding.
    /// </summary>
    [VKRequestOverride]
    public float? Temperature { get; init; }

    /// <summary>
    /// Gets the optional AI provider override for transcription.
    /// </summary>
    [VKRequestOverride]
    public VKAIProviderType? Provider { get; init; }

    /// <summary>
    /// Gets the optional model identifier override for transcription.
    /// </summary>
    [VKRequestOverride]
    public string? ModelId { get; init; }

    /// <summary>
    /// Gets the maximum permitted audio duration in seconds. Defaults to 600s (10 minutes).
    /// </summary>
    public int MaxAudioDurationSeconds { get; init; } = 600;

    /// <summary>
    /// Gets the maximum permitted audio payload size in bytes for seekable streams. Defaults to 25 MiB.
    /// </summary>
    public long MaxAudioBytes { get; init; } = 25 * 1024 * 1024;

    /// <summary>
    /// Gets a value indicating whether an empty/silent transcription should fail with a validation error.
    /// </summary>
    public bool FailOnEmptyTranscript { get; init; } = false;

    /// <summary>
    /// Gets a value indicating whether leading and trailing whitespace should be trimmed from transcribed text.
    /// </summary>
    public bool TrimWhitespace { get; init; } = true;
}
