using System;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Provides the semantic description for an enum member used in a <see cref="VKIntentKind.Choice"/> or
/// <see cref="VKIntentKind.Score"/> intent question.
/// </summary>
[AttributeUsage(AttributeTargets.Field, Inherited = false, AllowMultiple = false)]
public sealed class VKIntentChoiceAttribute(string description) : Attribute
{
    /// <summary>
    /// Gets the semantic description of this choice option.
    /// </summary>
    public string Description { get; } = description;
}
