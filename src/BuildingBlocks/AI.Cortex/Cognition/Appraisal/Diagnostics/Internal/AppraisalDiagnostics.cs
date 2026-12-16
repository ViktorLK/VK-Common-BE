using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Appraisal.Diagnostics.Internal;

/// <summary>
/// Source-generated logger messages and metrics for the Cognition/Appraisal slice.
/// Excludes raw user input and raw model responses per OR.01 and CTX-10.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Source-generated diagnostics declarations containing no business logic.")]
[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class AppraisalDiagnostics
{
    [VKMetricHistogram(
        VKAppraisalDiagnosticsConstants.Metrics.AppraisalDuration,
        Unit = "ms",
        Description = "Duration of single-turn pragmatic appraisal in milliseconds.")]
    public static partial void RecordAppraisalDuration(
        double durationMs,
        [VKMetricTag(VKAppraisalDiagnosticsConstants.Tags.Source)] string source,
        [VKMetricTag(VKAppraisalDiagnosticsConstants.Tags.HasUnstatedIntent)] bool hasUnstatedIntent);

    [VKMetricCounter(
        VKAppraisalDiagnosticsConstants.Metrics.RisksIdentified,
        Unit = "risks",
        Description = "Total number of potential risks identified during pragmatic appraisal.")]
    public static partial void RecordRisksIdentified(
        long count,
        [VKMetricTag(VKAppraisalDiagnosticsConstants.Tags.Source)] string source);

    [LoggerMessage(
        EventId = VKAppraisalDiagnosticsConstants.AppraisalCompletedEventId,
        Level = LogLevel.Debug,
        Message = "Pragmatic appraisal completed (Source={Source}, Outcomes={OutcomeCount}, Risks={RiskCount}, ElapsedMs={ElapsedMs}).")]
    public static partial void AppraisalCompleted(
        this ILogger logger,
        string source,
        int outcomeCount,
        int riskCount,
        long elapsedMs);

    [LoggerMessage(
        EventId = VKAppraisalDiagnosticsConstants.AppraisalTimeoutEventId,
        Level = LogLevel.Warning,
        Message = "Pragmatic appraisal SLA timeout after {TimeoutMs}ms, degrading to neutral fallback.")]
    public static partial void AppraisalTimeout(this ILogger logger, int timeoutMs);

    [LoggerMessage(
        EventId = VKAppraisalDiagnosticsConstants.AppraisalFailedEventId,
        Level = LogLevel.Warning,
        Message = "Pragmatic appraisal failed with error code {ErrorCode}, degrading to neutral fallback.")]
    public static partial void AppraisalFailed(this ILogger logger, string errorCode);

    [LoggerMessage(
        EventId = VKAppraisalDiagnosticsConstants.AppraisalStageSkippedEventId,
        Level = LogLevel.Debug,
        Message = "Appraisal stage skipped for Session {SessionId} ({Reason}).")]
    public static partial void AppraisalStageSkipped(this ILogger logger, string sessionId, string reason);
}
