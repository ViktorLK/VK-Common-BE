using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Intent.Diagnostics.Internal;

/// <summary>
/// Source-generated logger messages and metrics for the Cognition/Intent slice.
/// Excludes raw user input and raw model responses per OR.01 and CTX-10.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Source-generated diagnostics declarations containing no business logic.")]
[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class IntentDiagnostics
{
    [VKMetricHistogram(
        VKIntentDiagnosticsConstants.Metrics.ExtractionDuration,
        Unit = "ms",
        Description = "Duration of single-turn intent classification in milliseconds.")]
    public static partial void RecordExtractionDuration(
        double durationMs,
        [VKMetricTag(VKIntentDiagnosticsConstants.Tags.Source)] string source,
        [VKMetricTag(VKIntentDiagnosticsConstants.Tags.Target)] string target);

    [VKMetricCounter(
        VKIntentDiagnosticsConstants.Metrics.Extractions,
        Unit = "calls",
        Description = "Total number of single-turn intent classifications.")]
    public static partial void RecordExtraction(
        long count,
        [VKMetricTag(VKIntentDiagnosticsConstants.Tags.Source)] string source,
        [VKMetricTag(VKIntentDiagnosticsConstants.Tags.Target)] string target);

    [LoggerMessage(
        EventId = VKIntentDiagnosticsConstants.IntentExtractedEventId,
        Level = LogLevel.Debug,
        Message = "Intent extracted for target {TargetType} (Confidence={Confidence}, Source={Source}, ElapsedMs={ElapsedMs}).")]
    public static partial void IntentExtracted(this ILogger logger, string targetType, double confidence, string source, long elapsedMs);

    [LoggerMessage(
        EventId = VKIntentDiagnosticsConstants.IntentExtractionTimeoutEventId,
        Level = LogLevel.Warning,
        Message = "Intent extraction SLA timeout after {TimeoutMs}ms for target {TargetType}, degrading to fallback.")]
    public static partial void IntentExtractionTimeout(this ILogger logger, int timeoutMs, string targetType);

    [LoggerMessage(
        EventId = VKIntentDiagnosticsConstants.StructuredOutputFallbackEventId,
        Level = LogLevel.Debug,
        Message = "Structured output not supported by provider for target {TargetType}, falling back.")]
    public static partial void StructuredOutputFallback(this ILogger logger, string targetType);

    [LoggerMessage(
        EventId = VKIntentDiagnosticsConstants.IntentExtractionFailedEventId,
        Level = LogLevel.Warning,
        Message = "Intent extraction failed for target {TargetType} with error code {ErrorCode}, degrading to fallback.")]
    public static partial void IntentExtractionFailed(this ILogger logger, string targetType, string errorCode);

    [LoggerMessage(
        EventId = VKIntentDiagnosticsConstants.IntentStageSkippedPreResolvedEventId,
        Level = LogLevel.Debug,
        Message = "Intent stage skipped re-execution for Session {SessionId}; using pre-resolved VKIntentContext.")]
    public static partial void IntentStageSkippedPreResolved(this ILogger logger, string sessionId);

    [LoggerMessage(
        EventId = VKIntentDiagnosticsConstants.IntentStageSkippedModeEventId,
        Level = LogLevel.Debug,
        Message = "Intent stage skipped for Session {SessionId} due to WeaveOnly/Sandbox mode.")]
    public static partial void IntentStageSkippedMode(this ILogger logger, string sessionId);

    [LoggerMessage(
        EventId = VKIntentDiagnosticsConstants.IntentStrategyEscalatedEventId,
        Level = LogLevel.Debug,
        Message = "Intent strategy escalated from {FromStrategy} to {ToStrategy} for target {TargetType}.")]
    public static partial void IntentStrategyEscalated(this ILogger logger, string fromStrategy, string toStrategy, string targetType);

    [LoggerMessage(
        EventId = VKIntentDiagnosticsConstants.IntentFieldConfidenceFallbackEventId,
        Level = LogLevel.Debug,
        Message = "One or more intent fields fell back to default due to MinConfidence threshold for target {TargetType}.")]
    public static partial void IntentFieldConfidenceFallback(this ILogger logger, string targetType);
}
