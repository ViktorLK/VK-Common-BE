namespace VK.Blocks.AI.Cortex.Evals.Cognition.Intent.Models;

/// <summary>
/// Represents one labeled evaluation case for <see cref="VK.Blocks.AI.Cortex.Cognition.Intent.Models.VKDefaultTurnIntent"/>.
/// </summary>
public sealed record IntentEvalCase
{
    /// <summary>
    /// Gets the stable case identifier.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the scenario category (e.g., <c>no-reply</c>, <c>chat</c>, <c>recall</c>, <c>tool</c>, <c>mixed</c>).
    /// </summary>
    public required string Category { get; init; }

    /// <summary>
    /// Gets the language tag of the user input (e.g., <c>en</c>, <c>ja</c>, <c>zh</c>).
    /// </summary>
    public required string Language { get; init; }

    /// <summary>
    /// Gets the current user input being triaged.
    /// </summary>
    public required string Input { get; init; }

    /// <summary>
    /// Gets optional preceding conversation turns.
    /// </summary>
    public required IReadOnlyList<IntentEvalHistoryTurn> RecentTurns { get; init; }

    /// <summary>
    /// Gets the expected value for <c>ShouldReply</c>.
    /// </summary>
    public required bool ExpectedShouldReply { get; init; }

    /// <summary>
    /// Gets the expected value for <c>NeedsRecall</c>.
    /// </summary>
    public required bool ExpectedNeedsRecall { get; init; }

    /// <summary>
    /// Gets the expected value for <c>NeedsTool</c>.
    /// </summary>
    public required bool ExpectedNeedsTool { get; init; }
}
