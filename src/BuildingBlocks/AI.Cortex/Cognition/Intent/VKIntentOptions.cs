using VK.Blocks.AI.Cortex.Cognition.Intent.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Configuration options for the Cognition/Intent feature slice.
/// Follows BB.05, BB.07, AP.04, and AP.05.
/// </summary>
[VKOptions(ArgsMode = VKArgsGenerationMode.Explicit, GenerateMerge = true)]
public sealed partial record VKIntentOptions : IVKToggleableBlockOptions
{
    /// <summary>
    /// Gets a value indicating whether intent extraction is enabled.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Gets the SLA timeout for LLM intent extraction in milliseconds.
    /// Default: 500ms.
    /// </summary>
    [VKRequestOverride]
    public int ExtractionTimeoutMs { get; init; } = 500;

    /// <summary>
    /// Gets the share (0.0 to 1.0) of the remaining turn deadline allocated to intent triage when <c>RemainingTurnDeadline</c> is supplied.
    /// Default: 0.15.
    /// </summary>
    [VKRequestOverride]
    public double BudgetShare { get; init; } = 0.15;

    /// <summary>
    /// Gets the maximum number of recent chat history messages to include in the intent prompt.
    /// Default: 3.
    /// </summary>
    [VKRequestOverride]
    public int MaxHistoryMessages { get; init; } = 3;

    /// <summary>
    /// Gets the number of recent turns fed as shared input for declarative intent evaluation.
    /// Default: 6.
    /// </summary>
    [VKRequestOverride]
    public int SharedInputTurns { get; init; } = 6;

    /// <summary>
    /// Gets the maximum input token budget for the shared context window in declarative intent evaluation.
    /// Default: 1024.
    /// </summary>
    [VKRequestOverride]
    public int MaxInputTokens { get; init; } = 1024;

    /// <summary>
    /// Gets the explicit closed-set evaluation strategy for declarative intent contracts.
    /// Default: <see cref="VKIntentStrategy.StructuredOutput"/>.
    /// </summary>
    [VKRequestOverride]
    public VKIntentStrategy Strategy { get; init; } = VKIntentStrategy.StructuredOutput;

    /// <summary>
    /// Gets the optional explicit escalation strategy when the primary strategy is unsupported or returns low confidence.
    /// </summary>
    [VKRequestOverride]
    public VKIntentStrategy? EscalateTo { get; init; }

    /// <summary>
    /// Gets a value indicating whether to prefer structured JSON output via <see cref="IVKStructuredOutputProcessor"/>.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool PreferStructuredOutput { get; init; } = true;

    /// <summary>
    /// Gets the minimum confidence threshold below which results are treated as low-confidence.
    /// Default: 0.4.
    /// </summary>
    [VKRequestOverride]
    public double LowConfidenceThreshold { get; init; } = 0.4;

    /// <summary>
    /// Gets the default confidence threshold.
    /// Default: 0.5.
    /// </summary>
    [VKRequestOverride]
    public double ConfidenceThreshold { get; init; } = 0.5;

    /// <summary>
    /// Gets the optional Synapse routing profile name for the intent triage LLM call.
    /// </summary>
    [VKRequestOverride]
    public string? RoutingProfile { get; init; }

    /// <summary>
    /// Gets the optional model identifier override for Stage 1 native Decisions API evaluation (<see cref="VKIntentStrategy.Decisions"/>).
    /// </summary>
    [VKRequestOverride]
    public string? DecisionModelId { get; init; }

    /// <summary>
    /// Gets the optional model identifier override for generative and structured-output LLM calls
    /// (Stage 1 <see cref="VKIntentStrategy.StructuredOutput"/> / <c>EscalateTo</c>, Stage 2 <c>[VKIntentGenerate]</c>, and <c>RouteAsync</c>).
    /// </summary>
    [VKRequestOverride]
    public string? GenerationModelId { get; init; }

    /// <summary>
    /// Gets a value indicating whether intent context should be injected into the prompt tapestry.
    /// Default: true.
    /// </summary>
    [VKRequestOverride]
    public bool EnablePromptInjection { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether <see cref="VKIntentContext.ShouldRespond"/> = false completes the turn early.
    /// Default: false.
    /// </summary>
    [VKRequestOverride]
    public bool RespectShouldRespondGating { get; init; } = false;

    /// <summary>
    /// Gets the prompt layout relative depth anchor for intent context.
    /// Default: AfterPersona.
    /// </summary>
    [VKRequestOverride]
    public VKPromptRelativeDepth RelativeDepth { get; init; } = VKPromptRelativeDepth.AfterPersona;

    /// <summary>
    /// Gets the fine-tuning depth priority within the relative anchor (0-999).
    /// Default: 600.
    /// </summary>
    [VKRequestOverride]
    public int DepthPriority { get; init; } = 600;

    /// <summary>
    /// Gets the base system prompt used to instruct the classifier.
    /// </summary>
    [VKRequestOverride]
    public string BaseSystemPrompt { get; init; } = IntentMetaPrompts.DefaultBaseSystemPrompt;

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
