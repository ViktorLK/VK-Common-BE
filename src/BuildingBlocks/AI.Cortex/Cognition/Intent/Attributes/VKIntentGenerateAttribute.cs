using System;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Declares a conditional generative field (e.g., query cue) on a <see cref="VKIntentContractAttribute"/> record.
/// Executed only when <see cref="When"/> (if specified) evaluates to <c>true</c> and reply gating passes.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
public sealed class VKIntentGenerateAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the infrastructure role interpreted by <c>AI.Cortex</c>.
    /// </summary>
    public VKIntentRole Role { get; set; } = VKIntentRole.None;

    /// <summary>
    /// Gets or sets the name of a boolean property on the same contract that gates execution of this generator.
    /// </summary>
    public string? When { get; set; }

    /// <summary>
    /// Gets or sets the generation instructions for this field.
    /// </summary>
    public string Instructions { get; set; } = string.Empty;
}
