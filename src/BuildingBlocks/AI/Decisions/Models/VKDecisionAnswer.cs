using System.Collections.Generic;

namespace VK.Blocks.AI;

/// <summary>
/// Represents the evaluated answer for a single <see cref="VKDecisionQuestion"/>.
/// </summary>
public sealed record VKDecisionAnswer
{
    /// <summary>
    /// Gets the question identifier matching <see cref="VKDecisionQuestion.Name"/>.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the evaluated question type.
    /// </summary>
    public required VKDecisionQuestionType Type { get; init; }

    /// <summary>
    /// Gets the boolean decision for <see cref="VKDecisionQuestionType.YesNo"/> questions, if available.
    /// </summary>
    public bool? YesNo { get; init; }

    /// <summary>
    /// Gets the selected option key for <see cref="VKDecisionQuestionType.Choice"/> questions, if available.
    /// </summary>
    public string? Choice { get; init; }

    /// <summary>
    /// Gets the normalized score in [0, 1] for <see cref="VKDecisionQuestionType.Score"/> (or probability for <see cref="VKDecisionQuestionType.YesNo"/>).
    /// </summary>
    public double? Score { get; init; }

    /// <summary>
    /// Gets the engine confidence in [0, 1] for this answer.
    /// </summary>
    public double Confidence { get; init; }

    /// <summary>
    /// Gets the optional per-option probability distribution returned by the provider.
    /// </summary>
    public IReadOnlyDictionary<string, double>? Probabilities { get; init; }
}
