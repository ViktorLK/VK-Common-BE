using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Configuration options for the Cognition/Attention feature slice.
/// Follows BB.05, BB.07, AP.04, and AP.05.
/// </summary>
[VKOptions(ArgsMode = VKArgsGenerationMode.Explicit, GenerateMerge = true)]
public sealed partial record VKAttentionOptions : IVKToggleableBlockOptions
{
    /// <summary>
    /// Gets a value indicating whether the Attention filter is enabled.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Gets the maximum number of elective items admitted into working memory focus (Miller's law bound).
    /// Mandatory items are never counted against or truncated by this limit ([CTX-10]).
    /// Default: 5.
    /// </summary>
    [VKRequestOverride]
    public int MaxFocusItems { get; init; } = 5;

    /// <summary>
    /// Gets the minimum saliency score (0.0 to 1.0) required for an elective item to enter focus.
    /// Default: 0.6.
    /// </summary>
    [VKRequestOverride]
    public double SaliencyThreshold { get; init; } = 0.6;

    /// <summary>
    /// Gets a value indicating whether deterministic lexical token overlap boosts elective candidate saliency.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool EnableLexicalBoost { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the single highest-scoring elective item is retained if none meet <see cref="SaliencyThreshold"/>.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool RetainTopFallbackItem { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether recent Psyche Echoes are included as attention candidates.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool IncludeRecentEchoes { get; init; } = true;

    /// <summary>
    /// Gets the maximum number of recent Psyche Echoes considered as attention candidates.
    /// Default: 4.
    /// </summary>
    [VKRequestOverride]
    public int MaxEchoCandidates { get; init; } = 4;

    /// <summary>
    /// Gets a value indicating whether attention focus should be injected into the prompt tapestry.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool EnablePromptInjection { get; init; } = true;

    /// <summary>
    /// Gets the prompt layout relative depth anchor for attention focus.
    /// Default: AfterPersona.
    /// </summary>
    [VKRequestOverride]
    public VKPromptRelativeDepth RelativeDepth { get; init; } = VKPromptRelativeDepth.AfterPersona;

    /// <summary>
    /// Gets the fine-tuning depth priority within the relative anchor (0-999).
    /// Default: 800.
    /// </summary>
    [VKRequestOverride]
    public int DepthPriority { get; init; } = 800;
}
