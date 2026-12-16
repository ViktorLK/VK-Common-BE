using System;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Declares a closed-set intent triage question on a property of a <see cref="VKIntentContractAttribute"/> record.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
public sealed class VKIntentQuestionAttribute(VKIntentKind kind) : Attribute
{
    /// <summary>
    /// Gets the closed-set question kind.
    /// </summary>
    public VKIntentKind Kind { get; } = kind;

    /// <summary>
    /// Gets or sets the infrastructure role interpreted by <c>AI.Cortex</c>.
    /// </summary>
    public VKIntentRole Role { get; set; } = VKIntentRole.None;

    /// <summary>
    /// Gets or sets the minimum confidence threshold (0.0 to 1.0) required to accept the evaluated value.
    /// </summary>
    public double MinConfidence { get; set; } = 0.5;

    /// <summary>
    /// Gets or sets the classification instructions for this question.
    /// </summary>
    public string Instructions { get; set; } = string.Empty;
}
