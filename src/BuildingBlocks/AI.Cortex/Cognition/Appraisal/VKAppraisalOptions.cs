using VK.Blocks.AI.Cortex.Cognition.Appraisal.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Configuration options for the Cognition/Appraisal feature slice.
/// Follows BB.05, BB.07, AP.04, and AP.05.
/// </summary>
[VKOptions(ArgsMode = VKArgsGenerationMode.Explicit, GenerateMerge = true)]
public sealed partial record VKAppraisalOptions : IVKToggleableBlockOptions
{
    /// <summary>
    /// Gets a value indicating whether pragmatic appraisal is enabled.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Gets the SLA timeout for pragmatic appraisal in milliseconds.
    /// Default: 1500ms.
    /// </summary>
    [VKRequestOverride]
    public int TimeoutMs { get; init; } = 1500;

    /// <summary>
    /// Gets a value indicating whether to prefer structured JSON output via <see cref="IVKStructuredOutputProcessor"/>.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool PreferStructuredOutput { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether risk anticipation is actively evaluated during appraisal.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool EnableRiskAnticipation { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether Theory of Mind (unstated intent) is evaluated during appraisal.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool EnableTheoryOfMind { get; init; } = true;

    /// <summary>
    /// Gets the maximum number of recent chat history messages to include in the appraisal prompt.
    /// Default: 3.
    /// </summary>
    [VKRequestOverride]
    public int MaxHistoryMessages { get; init; } = 3;

    /// <summary>
    /// Gets the optional Synapse routing profile name for the appraisal LLM call.
    /// </summary>
    [VKRequestOverride]
    public string? RoutingProfile { get; init; }

    /// <summary>
    /// Gets the optional model identifier override for the appraisal LLM call.
    /// </summary>
    [VKRequestOverride]
    public string? ModelId { get; init; }

    /// <summary>
    /// Gets a value indicating whether appraisal insights should be injected into the prompt tapestry.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool EnablePromptInjection { get; init; } = true;

    /// <summary>
    /// Gets the prompt layout relative depth anchor for appraisal insights.
    /// Default: AfterPersona.
    /// </summary>
    [VKRequestOverride]
    public VKPromptRelativeDepth RelativeDepth { get; init; } = VKPromptRelativeDepth.AfterPersona;

    /// <summary>
    /// Gets the fine-tuning depth priority within the relative anchor (0-999).
    /// Default: 400.
    /// </summary>
    [VKRequestOverride]
    public int DepthPriority { get; init; } = 400;

    /// <summary>
    /// Gets the base system prompt used to instruct the pragmatic appraiser.
    /// </summary>
    [VKRequestOverride]
    public string BaseSystemPrompt { get; init; } = AppraisalMetaPrompts.DefaultBaseSystemPrompt;

    /// <summary>
    /// Gets optional additional domain instructions appended to the base system prompt.
    /// </summary>
    [VKRequestOverride]
    public string? Instruction { get; init; }

    /// <summary>
    /// Gets an optional full system prompt override, replacing the base prompt entirely.
    /// </summary>
    [VKRequestOverride]
    public string? SystemPromptOverride { get; init; }
}
