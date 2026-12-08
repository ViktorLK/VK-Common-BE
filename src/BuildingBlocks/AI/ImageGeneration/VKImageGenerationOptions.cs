using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Options for the image generation feature.
/// </summary>
[VKOptions(ArgsMode = VKArgsGenerationMode.Explicit, GenerateMerge = true, ArgsBaseType = typeof(IVKAIArgs))]
public sealed partial record VKImageGenerationOptions : IVKToggleableBlockOptions, IVKAIProviderOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether the image generation feature is enabled.
    /// </summary>
    public bool Enabled { get; init; } = true;

    // --- Connection ---
    [VKRequestOverride]
    public VKAIProviderType? Provider { get; init; }
    [VKRequestOverride]
    public string? ModelId { get; init; }

    // --- Specific Settings ---
    [VKRequestOverride]
    public int? Width { get; init; } = 1024;
    [VKRequestOverride]
    public int? Height { get; init; } = 1024;
    [VKRequestOverride]
    public string? AspectRatio { get; init; }
}
