using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Configuration settings for the Audio Transcription feature.
/// </summary>
[VKOptions(ArgsMode = VKArgsGenerationMode.Explicit, GenerateMerge = true, ArgsBaseType = typeof(IVKAIArgs))]
public sealed partial record VKTranscriptionOptions : IVKToggleableBlockOptions, IVKAIProviderOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether Transcription feature is enabled.
    /// Defaults to false.
    /// </summary>
    public bool Enabled { get; init; } = false;

    // --- Connection ---
    [VKRequestOverride]
    public VKAIProviderType? Provider { get; init; }
    [VKRequestOverride]
    public string? ModelId { get; init; }

    // --- Audio Transcription Specific ---
    [VKRequestOverride]
    public string? Language { get; init; }
    [VKRequestOverride]
    public bool? Translate { get; init; } = false;
    [VKRequestOverride]
    public bool? EnableDiarization { get; init; } = false;
    [VKRequestOverride]
    public bool? EnableTimestamps { get; init; } = true;
    [VKRequestOverride]
    public float? Temperature { get; init; } = 0.0f;
    [VKRequestOverride]
    public string? ResponseFormat { get; init; } = "json";
}
