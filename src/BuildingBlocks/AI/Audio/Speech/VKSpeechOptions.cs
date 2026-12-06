using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Configuration settings for the Audio Speech (TTS) feature.
/// </summary>
[VKOptions(ArgsMode = VKArgsGenerationMode.Explicit, GenerateMerge = true, ArgsBaseType = typeof(IVKAIArgs))]
public sealed partial record VKSpeechOptions : IVKToggleableBlockOptions, IVKAIProviderOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether Speech feature is enabled.
    /// Defaults to false.
    /// </summary>
    public bool Enabled { get; init; } = false;

    // --- Connection ---
    [VKRequestOverride]
    public VKAIProviderType? Provider { get; init; }
    [VKRequestOverride]
    public string? ModelId { get; init; }

    // --- Audio Speech Specific ---
    [VKRequestOverride]
    public string? Voice { get; init; } = "alloy";
    [VKRequestOverride]
    public string? AudioFormat { get; init; } = "mp3";
    [VKRequestOverride]
    public float? Speed { get; init; } = 1.0f;
    [VKRequestOverride]
    public float? Pitch { get; init; } = 0.0f;
    [VKRequestOverride]
    public string? Style { get; init; }
}
