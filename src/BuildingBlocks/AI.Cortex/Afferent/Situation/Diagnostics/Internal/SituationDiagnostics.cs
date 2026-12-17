using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Situation.Diagnostics.Internal;

/// <summary>
/// Source-generated logger messages and metrics for Situational Presence stage.
/// Follows BB.04 and OR.01.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Source-generated diagnostics logger declarations containing no business logic.")]
[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class SituationDiagnostics
{
    // --- Source Generated Metrics (BB.04) ---

    [VKMetricCounter(
        VKSituationDiagnosticsConstants.Metrics.SituationsResolvedCount,
        Unit = "situations",
        Description = "Total number of situational presences resolved and injected into prompt context.")]
    public static partial void RecordSituationsResolved(
        long count,
        [VKMetricTag(VKSituationDiagnosticsConstants.Tags.StageName)] string stage);

    // --- [LoggerMessage] Generators (OR.01) ---

    [LoggerMessage(
        EventId = VKSituationDiagnosticsConstants.Logs.SituationResolved,
        Level = LogLevel.Debug,
        Message = "Resolved Situation {SituationId}. TimeZone: {TimeZoneId}, Channel: {Channel}")]
    public static partial void SituationResolved(this ILogger logger, VKSituationId situationId, string? timeZoneId, string? channel);

    [LoggerMessage(
        EventId = VKSituationDiagnosticsConstants.Logs.SituationRendered,
        Level = LogLevel.Debug,
        Message = "Situation system prompt rendered for {SituationId} ({Length} chars)")]
    public static partial void SituationRendered(this ILogger logger, VKSituationId situationId, int length);

    [LoggerMessage(
        EventId = VKSituationDiagnosticsConstants.Logs.SituationCaptureFailed,
        Level = LogLevel.Error,
        Message = "Failed to capture situational presence for situation {SituationId}")]
    public static partial void SituationCaptureFailed(this ILogger logger, Exception ex, VKSituationId situationId);
}
