using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Immutable per-turn client ambient telemetry supplied by the client environment or caller.
/// Complies with AP.01 (sealed record) and AP.07 (non-intrusive explicit context).
/// </summary>
public sealed record VKSituationTelemetry
{
    /// <summary>
    /// Gets the detected or requested timezone identifier (e.g., "Asia/Tokyo", "UTC").
    /// </summary>
    public string? TimeZoneId { get; init; }

    /// <summary>
    /// Gets the client interaction channel (e.g., "WebConsole", "Discord", "Teams").
    /// </summary>
    public string? Channel { get; init; }

    /// <summary>
    /// Gets the client rendering capabilities (e.g., ["Markdown", "Mermaid"]).
    /// </summary>
    public IReadOnlyList<string> ClientCapabilities { get; init; } = [];

    /// <summary>
    /// Gets the physical or virtual scene location.
    /// </summary>
    public string? Location { get; init; }

    /// <summary>
    /// Gets the ambient acoustic noise level or setting.
    /// </summary>
    public string? AmbientNoiseLevel { get; init; }

    /// <summary>
    /// Gets contextual tags describing the physical scene.
    /// </summary>
    public IReadOnlyList<string> EnvironmentTags { get; init; } = [];
}
