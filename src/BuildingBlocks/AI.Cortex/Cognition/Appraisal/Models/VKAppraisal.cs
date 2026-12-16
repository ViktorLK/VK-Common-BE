using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Stateless single-turn pragmatic subtext and Theory of Mind appraisal result ([CTX-08]).
/// Advisory only; never directly mutates relationship, memory, or persona state.
/// Follows AP.01.
/// </summary>
public sealed record VKAppraisal
{
    /// <summary>
    /// Gets a concise synthesized summary of the pragmatic subtext appraisal.
    /// </summary>
    public string Summary { get; init; } = string.Empty;

    /// <summary>
    /// Gets the inferred unstated intent or implicit user expectation (Theory of Mind).
    /// </summary>
    public string? UnstatedIntent { get; init; }

    /// <summary>
    /// Gets the inferred pragmatic tone or conversational stance (e.g., "Guarded", "SeekingReassurance", "Playful").
    /// </summary>
    public string? PragmaticTone { get; init; }

    /// <summary>
    /// Gets the list of anticipated next outcomes or branch predictions.
    /// </summary>
    public IReadOnlyList<VKAppraisalOutcome> AnticipatedOutcomes { get; init; } = [];

    /// <summary>
    /// Gets the list of potential conversational risks or misunderstandings identified.
    /// </summary>
    public IReadOnlyList<VKAppraisalRisk> PotentialRisks { get; init; } = [];

    /// <summary>
    /// Gets the overall confidence score of the appraisal (0.0 to 1.0).
    /// </summary>
    public double Confidence { get; init; } = 0.5;

    /// <summary>
    /// Gets the source of the appraisal (e.g., "LLM.StructuredSeam", "LLM.NativeStructured", "NoOp", "Fallback.SLATimeout").
    /// </summary>
    public string? Source { get; init; }
}
