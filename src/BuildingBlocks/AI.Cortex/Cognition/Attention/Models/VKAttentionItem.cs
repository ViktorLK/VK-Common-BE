namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Represents a candidate piece of information (memory, knowledge, directive, or history)
/// evaluated for semantic attention salience.
/// Follows AP.01.
/// </summary>
public sealed record VKAttentionItem
{
    /// <summary>
    /// Gets the unique identifier for this information item.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the category or provenance source of this item (e.g., "Directive", "Safety", "Constitution", "Knowledge", "History", "Context").
    /// </summary>
    public required string Source { get; init; }

    /// <summary>
    /// Gets the text payload of the item.
    /// </summary>
    public required string Content { get; init; }

    /// <summary>
    /// Gets the computed saliency score (0.0 to 1.0) indicating relevance to the immediate cognitive task.
    /// </summary>
    public required double SaliencyScore { get; init; }

    /// <summary>
    /// Gets a value indicating whether this item represents a mandatory constitutional or safety instruction
    /// that must never be suppressed or truncated ([CTX-10]).
    /// </summary>
    public bool IsMandatory { get; init; }

    /// <summary>
    /// Gets the optional rationale or justification for why this item was selected or scored.
    /// </summary>
    public string? Rationale { get; init; }
}
