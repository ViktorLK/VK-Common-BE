namespace VK.Blocks.AI.Psyche;

/// <summary>
/// Well-known advisory codes emitted by the Prompt Cache Advisor (PCA).
/// </summary>
public static class VKPromptCacheWarningCodes
{
    /// <summary>
    /// A volatile variable (such as CurrentTime or RequestId) was placed within or before a static/warm prompt prefix.
    /// </summary>
    public const string VolatileVariableBeforeStaticPrefix = "PCA001_VolatileVariableBeforeStaticPrefix";

    /// <summary>
    /// A per-turn dynamic or RAG knowledge segment was placed before static/warm prompt prefixes.
    /// </summary>
    public const string DynamicSegmentBeforeStaticPrefix = "PCA002_DynamicSegmentBeforeStaticPrefix";
}

/// <summary>
/// Represents a single non-intrusive prompt cache advisory warning emitted during weaving (AP.07).
/// </summary>
public sealed record VKPromptCacheWarning
{
    /// <summary>
    /// Gets the structured advisory code (see <see cref="VKPromptCacheWarningCodes"/>).
    /// </summary>
    public required string Code { get; init; }

    /// <summary>
    /// Gets a concise, actionable explanation of how implicit LLM prefix caching is affected.
    /// </summary>
    public required string Message { get; init; }

    /// <summary>
    /// Gets the optional XML tag name of the offending prompt segment.
    /// </summary>
    public string? SegmentTagName { get; init; }

    /// <summary>
    /// Gets the linearized layout order of the offending prompt segment.
    /// </summary>
    public int LayoutOrder { get; init; }

    /// <summary>
    /// Gets the volatile variable name that triggered this warning, if applicable.
    /// </summary>
    public string? VariableName { get; init; }

    /// <summary>
    /// Gets the estimated token count of static/warm prefix segments invalidated by this placement.
    /// </summary>
    public int AffectedStaticTokenCount { get; init; }
}
