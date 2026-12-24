using System;
using System.Collections.Generic;
using VK.Blocks.AI.Psyche.Common.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche;

/// <summary>
/// Controls the global behavior and strict layout constraints of the Weaving Engine.
/// Follows BB.05 (Options pattern with sealed record).
/// Uses <see cref="VKArgsGenerationMode.Implicit"/> so all options are automatically available for request-level override.
/// </summary>
[VKOptions(ArgsMode = VKArgsGenerationMode.Implicit, GenerateMerge = true)]
public sealed partial record VKWeavingOptions : IVKBlockOptions
{
    private static readonly string[] DefaultVolatileVariables =
    [
        "CurrentTime",
        "Timestamp",
        "UtcNow",
        "Now",
        "RequestId",
        "TraceId",
        "CorrelationId",
        "Nonce",
        "Random",
        "TurnId",
        "SessionTurnId"
    ];

    /// <summary>
    /// Gets the optional maximum context token budget.
    /// If null (default), dynamically uses the physical ContextWindowSize from <see cref="IVKAIModelCatalog"/>.
    /// </summary>
    public int? MaxContextBudget { get; init; } = null;

    /// <summary>
    /// Gets the reserved token budget allocated for LLM response generation when not specified in args.
    /// Default is 2,048.
    /// </summary>
    public int ResponseReservedTokens { get; init; } = 2048;

    /// <summary>
    /// Gets the default separator between segments and coalesced prompt items.
    /// Default is <see cref="Common.Internal.PsycheConstants.Separators.SegmentSeparator"/> ("\n\n").
    /// </summary>
    public string SegmentSeparator { get; init; } = PsycheConstants.Separators.SegmentSeparator;

    /// <summary>
    /// Gets whether to sanitize template variables (escaping XML tags and stripping ChatML control tokens)
    /// to prevent prompt injection. Default is true.
    /// </summary>
    public bool SanitizeVariables { get; init; } = true;

    /// <summary>
    /// Gets the maximum character length permitted for any single placeholder replacement value.
    /// If exceeded, the replacement task returns a failure to prevent memory exhaustion or DoS attacks.
    /// Default is 32,768 characters. Set to null to disable length enforcement.
    /// </summary>
    public int? MaxReplacementLength { get; init; } = 32_768;

    /// <summary>
    /// Gets whether the non-intrusive Prompt Cache Advisor (PCA) is enabled during weaving (AP.07).
    /// When enabled, emits structured warnings if volatile variables or per-turn RAG segments precede static/warm prefixes.
    /// Default is true.
    /// </summary>
    public bool EnableCacheAdvisor { get; init; } = true;

    /// <summary>
    /// Gets the list of template variable names treated as per-request volatile by the Prompt Cache Advisor.
    /// Matched case-insensitively.
    /// </summary>
    public IReadOnlyList<string> VolatileVariableNames { get; init; } = DefaultVolatileVariables;

    /// <summary>
    /// Gets whether derived sparse temporal markers are injected into the dialogue timeline during weaving.
    /// Stored echo history remains pure facts (<see cref="VKEchoTrace.CreatedAt"/>); markers are computed on demand
    /// after truncation by <see cref="IVKTemporalMarkerStrategy"/>. Default is false (opt-in per deployment, session, or request).
    /// </summary>
    public bool EnableTemporalMarkers { get; init; } = false;

    /// <summary>
    /// Gets the minimum elapsed duration between two adjacent messages required to emit a temporal marker.
    /// Default is 1 hour.
    /// </summary>
    public TimeSpan TemporalMarkerGapThreshold { get; init; } = TimeSpan.FromHours(1);

    /// <summary>
    /// Gets whether a temporal marker is emitted when adjacent messages cross a calendar day boundary,
    /// even if the elapsed duration is shorter than <see cref="TemporalMarkerGapThreshold"/>.
    /// Default is true.
    /// </summary>
    public bool TemporalMarkerOnDayChange { get; init; } = true;

    /// <summary>
    /// Gets whether a temporal marker is emitted immediately before the first message in the retained timeline window.
    /// Default is true.
    /// </summary>
    public bool TemporalMarkerBeforeFirstMessage { get; init; } = true;

    /// <summary>
    /// Gets the date/time format string used by the default temporal marker strategy.
    /// Default is <c>"yyyy-MM-dd HH:mm"</c>.
    /// </summary>
    public string TemporalMarkerFormat { get; init; } = "yyyy-MM-dd HH:mm";

    /// <summary>
    /// Gets an optional IANA or Windows time zone identifier used to format temporal markers (e.g. <c>"Asia/Tokyo"</c>).
    /// When null or unrecognized, each timestamp is formatted using its own offset.
    /// </summary>
    public string? TemporalMarkerTimeZoneId { get; init; } = null;
}
