using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Represents the crystallized semantic attention spotlight for the current turn.
/// Mandatory constitutional/safety items are preserved separately from bounded elective focus items ([CTX-10]).
/// Follows AP.01.
/// </summary>
public sealed record VKAttentionFocus
{
    /// <summary>
    /// Gets the protected mandatory directives and safety instructions that are never dropped or truncated.
    /// </summary>
    public IReadOnlyList<VKAttentionItem> MandatoryItems { get; init; } = [];

    /// <summary>
    /// Gets the bounded collection of elective items admitted into working memory focus.
    /// </summary>
    public required IReadOnlyList<VKAttentionItem> FocusedItems { get; init; }

    /// <summary>
    /// Gets the primary operational constraint or hard rule that must govern the current decision.
    /// </summary>
    public string? PrimaryConstraint { get; init; }

    /// <summary>
    /// Gets the critical entities or topics actively under the cognitive spotlight.
    /// </summary>
    public IReadOnlyList<string> KeyEntities { get; init; } = [];

    /// <summary>
    /// Gets the total number of deduplicated candidates evaluated.
    /// </summary>
    public int TotalCandidateCount { get; init; }

    /// <summary>
    /// Gets the number of elective candidates suppressed below threshold or focus cap.
    /// </summary>
    public int SuppressedCount { get; init; }
}
