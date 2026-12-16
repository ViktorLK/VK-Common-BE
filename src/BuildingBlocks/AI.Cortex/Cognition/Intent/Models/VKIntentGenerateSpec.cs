namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Compile-time metadata describing a conditional <see cref="VKIntentGenerateAttribute"/> property.
/// Follows AP.01.
/// </summary>
public sealed record VKIntentGenerateSpec
{
    /// <summary>
    /// Gets the property name on the contract record.
    /// </summary>
    public required string PropertyName { get; init; }

    /// <summary>
    /// Gets the infrastructure role.
    /// </summary>
    public VKIntentRole Role { get; init; } = VKIntentRole.None;

    /// <summary>
    /// Gets the gating boolean property name, if any.
    /// </summary>
    public string? WhenPropertyName { get; init; }

    /// <summary>
    /// Gets the generation instructions for this field.
    /// </summary>
    public string Instructions { get; init; } = string.Empty;
}
