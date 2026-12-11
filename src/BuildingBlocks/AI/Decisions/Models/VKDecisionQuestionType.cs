namespace VK.Blocks.AI;

/// <summary>
/// Classifies the evaluation shape of a native Decisions API question.
/// </summary>
public enum VKDecisionQuestionType : byte
{
    /// <summary>
    /// Binary yes/no predicate evaluation.
    /// </summary>
    YesNo = 0,

    /// <summary>
    /// Mutually exclusive categorical choice from a fixed set of options.
    /// </summary>
    Choice = 1,

    /// <summary>
    /// Continuous normalized score evaluation in [0, 1].
    /// </summary>
    Score = 2
}
