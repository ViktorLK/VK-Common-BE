using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Configuration options for Efferent Audio (Text-to-Speech) egress synthesis.
/// Supports explicit per-request overrides via generated <see cref="VKEfferentAudioArgs"/>.
/// </summary>
[VKOptions(ArgsMode = VKArgsGenerationMode.Explicit, GenerateMerge = true)]
public sealed partial record VKEfferentAudioOptions : IVKToggleableBlockOptions
{
    /// <summary>
    /// Gets a value indicating whether Efferent Audio synthesis is enabled by default.
    /// Can be overridden per turn via <see cref="VKEfferentAudioArgs.Enabled"/>.
    /// </summary>
    [VKRequestOverride]
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Gets the default voice identifier (e.g., "alloy", "nova", or custom persona voice ID).
    /// </summary>
    [VKRequestOverride]
    public string DefaultVoice { get; init; } = "alloy";

    /// <summary>
    /// Gets the speaking rate multiplier in (0, 4]. Defaults to 1.0.
    /// </summary>
    [VKRequestOverride]
    public float Speed { get; init; } = 1.0f;

    /// <summary>
    /// Gets the optional pitch offset. Defaults to 0.0.
    /// </summary>
    [VKRequestOverride]
    public float Pitch { get; init; } = 0.0f;

    /// <summary>
    /// Gets the desired output audio format (e.g., "mp3", "wav", "opus", "pcm"). Defaults to "mp3".
    /// </summary>
    [VKRequestOverride]
    public string AudioFormat { get; init; } = "mp3";

    /// <summary>
    /// Gets the optional speaking style / emotional delivery hint (e.g., "cheerful", "whisper").
    /// </summary>
    [VKRequestOverride]
    public string? Style { get; init; }

    /// <summary>
    /// Gets the optional AI provider override for speech synthesis.
    /// </summary>
    [VKRequestOverride]
    public VKAIProviderType? Provider { get; init; }

    /// <summary>
    /// Gets the optional model identifier override for speech synthesis.
    /// </summary>
    [VKRequestOverride]
    public string? ModelId { get; init; }

    /// <summary>
    /// Gets the maximum characters per single TTS synthesis request before sentence chunking is applied.
    /// </summary>
    public int MaxTextLength { get; init; } = 4096;

    /// <summary>
    /// Gets the minimum character threshold before a weak clause delimiter (comma/semicolon) can trigger
    /// early first-sentence flush during streaming synthesis to reduce Time-To-First-Audio (TTFA).
    /// </summary>
    public int StreamingMinFirstSentenceChars { get; init; } = 12;

    /// <summary>
    /// Gets the hard character cap for the streaming sentence buffer before forcing a flush.
    /// </summary>
    public int StreamingMaxBufferChars { get; init; } = 240;

    /// <summary>
    /// Gets a value indicating whether Markdown syntax should be stripped before TTS synthesis.
    /// </summary>
    public bool StripMarkdown { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether fenced code blocks should be omitted before TTS synthesis.
    /// </summary>
    public bool StripCodeBlocks { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether raw HTTP/HTTPS URLs should be removed before TTS synthesis.
    /// </summary>
    public bool StripUrls { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether stage directions (e.g., <c>*smiles*</c>, <c>（笑）</c>) should be stripped.
    /// </summary>
    public bool StripStageDirections { get; init; } = false;
}
