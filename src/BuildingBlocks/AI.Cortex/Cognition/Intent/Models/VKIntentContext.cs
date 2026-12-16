using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Carries the stateless single-turn semantic intent triage result.
/// Priority fields are ordered first to support early consumption.
/// Follows AP.01 and CTX-08.
/// </summary>
public sealed record VKIntentContext
{
    /// <summary>
    /// Gets the primary identified intent.
    /// </summary>
    public VKIntent Intent { get; init; } = VKIntent.Chat;

    /// <summary>
    /// Gets the confidence score of the intent identification (0.0 to 1.0).
    /// </summary>
    public double Confidence { get; init; } = 1.0;

    /// <summary>
    /// Gets a value indicating whether the assistant should generate a response for this turn.
    /// </summary>
    public bool ShouldRespond { get; init; } = true;

    /// <summary>
    /// Gets the lightweight query cue for downstream memory or knowledge retrieval.
    /// </summary>
    public string? QueryCue { get; init; }

    /// <summary>
    /// Gets the persona hint for host-side persona routing/switching.
    /// </summary>
    public string? PersonaHint { get; init; }

    /// <summary>
    /// Gets the advisory routing profile hint for downstream model selection.
    /// </summary>
    public string? RoutingProfileHint { get; init; }

    /// <summary>
    /// Gets the detected primary emotion of the user (e.g., "Happy", "Frustrated", "Venting").
    /// </summary>
    public string? Emotion { get; init; }

    /// <summary>
    /// Gets the intensity of the detected emotion on a 1-10 scale.
    /// </summary>
    public int? EmotionIntensity { get; init; }

    /// <summary>
    /// Gets the complexity level of the user request ("Simple" | "Complex").
    /// </summary>
    public string? Complexity { get; init; }

    /// <summary>
    /// Gets the urgency level of the request ("Low" | "Medium" | "High").
    /// </summary>
    public string? Urgency { get; init; }

    /// <summary>
    /// Gets the domain/topic tag (e.g., "Technical", "Billing", "General").
    /// </summary>
    public string? Topic { get; init; }

    /// <summary>
    /// Gets the detected language code (e.g., "zh", "ja", "en").
    /// </summary>
    public string? Language { get; init; }

    /// <summary>
    /// Gets a value indicating whether fulfilling this request requires external knowledge or long-term memory retrieval.
    /// </summary>
    public bool RequiresKnowledge { get; init; }

    /// <summary>
    /// Gets a value indicating whether fulfilling this request requires external tool or API execution.
    /// </summary>
    public bool RequiresTool { get; init; }

    /// <summary>
    /// Gets the safety category classification ("Safe" | "Sensitive" | "Harmful").
    /// </summary>
    public string? SafetyCategory { get; init; }

    /// <summary>
    /// Gets the refined input or command extracted from the raw input.
    /// </summary>
    public string? RefinedInput { get; init; }

    /// <summary>
    /// Gets the schema version of this intent context for forward-compatible evolution.
    /// </summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>
    /// Gets the source of the intent resolution (e.g., "LLM.StructuredSeam", "LLM.NativeStructured", "Heuristic").
    /// </summary>
    public string? Source { get; init; }

    /// <summary>
    /// Gets additional metadata or parameters extracted from the input.
    /// </summary>
    public IReadOnlyDictionary<string, object> Metadata { get; init; } = new Dictionary<string, object>();
}
