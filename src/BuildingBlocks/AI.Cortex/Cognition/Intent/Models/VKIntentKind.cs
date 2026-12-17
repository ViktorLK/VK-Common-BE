namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Closed-set question kind for declarative intent properties.
/// Explicitly declared underlying type : byte per AP.01 and VK1102.
/// </summary>
public enum VKIntentKind : byte
{
    /// <summary>
    /// Binary true/false predicate evaluation.
    /// </summary>
    YesNo = 0,

    /// <summary>
    /// Bounded choice selection over an enum annotated with <see cref="VKIntentChoiceAttribute"/>.
    /// </summary>
    Choice = 1,

    /// <summary>
    /// Ordered rubric scoring over an enum annotated with <see cref="VKIntentChoiceAttribute"/>.
    /// </summary>
    Score = 2
}
