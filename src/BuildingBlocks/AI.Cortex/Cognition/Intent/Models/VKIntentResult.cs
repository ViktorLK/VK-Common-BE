using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Execution envelope wrapping a pure <typeparamref name="TIntent"/> payload with runtime triage telemetry.
/// Keeps execution metadata out of the model-facing intent DTO schema.
/// Follows AP.01 and CTX-08.
/// </summary>
/// <typeparam name="TIntent">The declarative intent contract type.</typeparam>
public sealed record VKIntentResult<TIntent> where TIntent : class
{
    /// <summary>
    /// Gets the resolved intent DTO value.
    /// </summary>
    public required TIntent Value { get; init; }

    /// <summary>
    /// Gets the per-field confidence scores (0.0 to 1.0) keyed by property name.
    /// </summary>
    public IReadOnlyDictionary<string, double> FieldConfidences { get; init; } = new Dictionary<string, double>();

    /// <summary>
    /// Gets the execution source identifier (e.g., "LLM.StructuredSeam", "Ingress.PreResolved", "Fallback.SLATimeout").
    /// </summary>
    public required string Source { get; init; }

    /// <summary>
    /// Gets a value indicating whether any field or the entire triage fell back to defaults.
    /// </summary>
    public bool UsedFallback { get; init; }

    /// <summary>
    /// Gets the total elapsed evaluation duration in milliseconds.
    /// </summary>
    public double ElapsedMs { get; init; }
}
