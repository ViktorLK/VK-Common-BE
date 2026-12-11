using System.Collections.Generic;

namespace VK.Blocks.AI;

/// <summary>
/// Represents a single structured question submitted to a native Decisions engine.
/// </summary>
public sealed record VKDecisionQuestion
{
    /// <summary>
    /// Gets the unique question identifier within the batch request.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the evaluation shape for this question.
    /// </summary>
    public required VKDecisionQuestionType Type { get; init; }

    /// <summary>
    /// Gets the evaluation instructions, predicate condition, or scoring rubric.
    /// </summary>
    public required string Instructions { get; init; }

    /// <summary>
    /// Gets the candidate options when <see cref="Type"/> is <see cref="VKDecisionQuestionType.Choice"/>.
    /// </summary>
    public IReadOnlyList<VKDecisionChoiceOption> Choices { get; init; } = [];
}
