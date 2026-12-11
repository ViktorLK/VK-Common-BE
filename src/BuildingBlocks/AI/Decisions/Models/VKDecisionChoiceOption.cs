namespace VK.Blocks.AI;

/// <summary>
/// Represents a candidate option for a <see cref="VKDecisionQuestionType.Choice"/> decision question.
/// </summary>
public sealed record VKDecisionChoiceOption
{
    /// <summary>
    /// Gets the canonical option key returned by the engine when selected.
    /// </summary>
    public required string Key { get; init; }

    /// <summary>
    /// Gets the natural-language description or criteria for selecting this option.
    /// </summary>
    public required string Description { get; init; }
}
