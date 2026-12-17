using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Compile-time metadata describing a closed-set <see cref="VKIntentQuestionAttribute"/> property.
/// Follows AP.01.
/// </summary>
public sealed record VKIntentQuestionSpec
{
    /// <summary>
    /// Gets the property name on the contract record.
    /// </summary>
    public required string PropertyName { get; init; }

    /// <summary>
    /// Gets the question kind.
    /// </summary>
    public required VKIntentKind Kind { get; init; }

    /// <summary>
    /// Gets the infrastructure role.
    /// </summary>
    public VKIntentRole Role { get; init; } = VKIntentRole.None;

    /// <summary>
    /// Gets the minimum confidence threshold required to accept the evaluated value.
    /// </summary>
    public double MinConfidence { get; init; } = 0.5;

    /// <summary>
    /// Gets the classification instructions for this question.
    /// </summary>
    public string Instructions { get; init; } = string.Empty;

    /// <summary>
    /// Gets the choice specifications when <see cref="Kind"/> is <see cref="VKIntentKind.Choice"/> or <see cref="VKIntentKind.Score"/>.
    /// </summary>
    public IReadOnlyList<VKIntentChoiceSpec> Choices { get; init; } = [];
}
