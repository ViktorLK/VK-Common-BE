namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Execution metadata produced during materialization lifecycle.
/// Complies with [AP.01].
/// </summary>
public sealed record VKMaterializationMetadata // [AP.01]
{
    /// <summary>
    /// The final effective expression mode used to obtain the valid response.
    /// </summary>
    public required VKAIEidosExpressionMode EffectiveMode { get; init; }

    /// <summary>
    /// The tolerance mode used for binding.
    /// </summary>
    public VKMaterializationToleranceMode ToleranceMode { get; init; } = VKMaterializationToleranceMode.Strict;

    /// <summary>
    /// Total duration in milliseconds spent on extraction, validation, and binding.
    /// </summary>
    public long DurationMs { get; init; }
}
