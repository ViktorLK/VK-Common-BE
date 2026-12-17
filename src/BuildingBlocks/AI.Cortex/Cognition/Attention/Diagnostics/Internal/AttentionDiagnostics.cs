using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Attention.Diagnostics.Internal;

/// <summary>
/// Source-generated logger messages and metrics for the Cognition/Attention slice.
/// Excludes raw user input per OR.01 and CTX-10.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Source-generated diagnostics declarations containing no business logic.")]
[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class AttentionDiagnostics
{
    [VKMetricCounter(
        VKAttentionDiagnosticsConstants.Metrics.CandidatesEvaluated,
        Unit = "items",
        Description = "Total number of attention candidates evaluated.")]
    public static partial void RecordCandidatesEvaluated(
        long count,
        [VKMetricTag(VKAttentionDiagnosticsConstants.Tags.TopCandidateSource)] string topSource);

    [VKMetricCounter(
        VKAttentionDiagnosticsConstants.Metrics.ItemsAdmitted,
        Unit = "items",
        Description = "Total number of items admitted into attention focus.")]
    public static partial void RecordItemsAdmitted(
        long count,
        [VKMetricTag(VKAttentionDiagnosticsConstants.Tags.TopCandidateSource)] string topSource);

    [VKMetricHistogram(
        VKAttentionDiagnosticsConstants.Metrics.FilterDuration,
        Unit = "ms",
        Description = "Duration of attention salience arbitration in milliseconds.")]
    public static partial void RecordFilterDuration(
        double durationMs,
        [VKMetricTag(VKAttentionDiagnosticsConstants.Tags.FocusCount)] int focusCount);

    [LoggerMessage(
        EventId = VKAttentionDiagnosticsConstants.AttentionFocusedSuccessEventId,
        Level = LogLevel.Debug,
        Message = "Attention focused: Candidates={CandidateCount}, Mandatory={MandatoryCount}, Admitted={AdmittedCount}, Suppressed={SuppressedCount}.")]
    public static partial void AttentionFocusedSuccess(
        this ILogger logger,
        int candidateCount,
        int mandatoryCount,
        int admittedCount,
        int suppressedCount);

    [LoggerMessage(
        EventId = VKAttentionDiagnosticsConstants.AttentionFilteringFailedEventId,
        Level = LogLevel.Warning,
        Message = "Attention filtering failed with error type {ErrorType}.")]
    public static partial void AttentionFilteringFailed(this ILogger logger, string errorType);

    [LoggerMessage(
        EventId = VKAttentionDiagnosticsConstants.AttentionStageSkippedEventId,
        Level = LogLevel.Debug,
        Message = "Attention stage skipped for Session {SessionId} ({Reason}).")]
    public static partial void AttentionStageSkipped(this ILogger logger, string sessionId, string reason);
}
