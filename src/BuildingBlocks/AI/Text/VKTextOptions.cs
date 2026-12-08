using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Options for the text generation feature.
/// </summary>
[VKOptions(ArgsMode = VKArgsGenerationMode.Implicit, GenerateMerge = true, ArgsBaseType = typeof(IVKAIArgs))]
public sealed partial record VKTextOptions : IVKToggleableBlockOptions, IVKAIProviderOptions
{
    /// <inheritdoc />
    [VKNoRequestOverride]
    public bool Enabled { get; init; } = true;

    // --- Connection ---
    public VKAIProviderType? Provider { get; init; }
    public string? ModelId { get; init; }

    // --- Text Specific ---
    public float? Temperature { get; init; } = 0.7f;
    public int? MaxTokens { get; init; } = 512;
    public float? TopP { get; init; } = 1.0f;
    public float? FrequencyPenalty { get; init; } = 0.0f;
    public float? PresencePenalty { get; init; } = 0.0f;
    public System.Collections.Generic.IReadOnlyList<string>? StopSequences { get; init; } = [];
}
