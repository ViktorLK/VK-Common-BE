namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Describes a single choice option for a <see cref="VKIntentKind.Choice"/> or <see cref="VKIntentKind.Score"/> question.
/// Follows AP.01.
/// </summary>
public sealed record VKIntentChoiceSpec
{
    /// <summary>
    /// Gets the enum member name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the semantic description from <see cref="VKIntentChoiceAttribute"/>.
    /// </summary>
    public required string Description { get; init; }
}
