namespace VK.Blocks.AI.Cortex.Evals.Cognition.Intent.Models;

/// <summary>
/// Represents a single historical conversation turn included as context for an intent evaluation case.
/// </summary>
public sealed record IntentEvalHistoryTurn
{
    /// <summary>
    /// Gets the turn speaker role (<c>user</c>, <c>assistant</c>, or <c>system</c>).
    /// </summary>
    public required string Role { get; init; }

    /// <summary>
    /// Gets the text content of the historical turn.
    /// </summary>
    public required string Content { get; init; }
}
