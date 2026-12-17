using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Structured output wrapper carrying the pure <typeparamref name="TIntent"/> contract alongside
/// per-field confidence scores during structured-output evaluation.
/// Follows AP.01.
/// </summary>
/// <typeparam name="TIntent">The declarative intent contract type.</typeparam>
public sealed record VKIntentStructuredEnvelope<TIntent> where TIntent : class
{
    /// <summary>
    /// Gets the evaluated intent contract payload.
    /// </summary>
    public TIntent? Intent { get; init; }

    /// <summary>
    /// Gets optional per-field confidence scores (0.0 to 1.0) keyed by property name.
    /// </summary>
    public Dictionary<string, double>? Confidences { get; init; }
}
