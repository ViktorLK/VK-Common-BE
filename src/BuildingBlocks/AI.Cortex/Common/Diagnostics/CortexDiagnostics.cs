using System;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Common.Diagnostics.Internal;

/// <summary>
/// Structured source-generated diagnostics and metrics for AI.Cortex building block.
/// Follows OR.01, BB.04.
/// </summary>
[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class CortexDiagnostics
{
    [LoggerMessage(
        EventId = 2001,
        Level = LogLevel.Information,
        Message = "Turn orchestration started for Session {SessionId} with Trace {TraceId}.")]
    public static partial void TurnOrchestrationStarted(this ILogger logger, string sessionId, string traceId);

    [LoggerMessage(
        EventId = 2002,
        Level = LogLevel.Information,
        Message = "Turn orchestration completed for Session {SessionId} with Trace {TraceId} in {ElapsedMs}ms. Tokens used: {TokensUsed}.")]
    public static partial void TurnOrchestrationCompleted(this ILogger logger, string sessionId, string traceId, double elapsedMs, long tokensUsed);

    [LoggerMessage(
        EventId = 2003,
        Level = LogLevel.Warning,
        Message = "Turn orchestration failed for Session {SessionId} with Trace {TraceId}: {Error}")]
    public static partial void TurnOrchestrationFailed(this ILogger logger, string sessionId, string traceId, string error);

    [LoggerMessage(
        EventId = 2004,
        Level = LogLevel.Information,
        Message = "Session {SessionId} boundary triggered. Initiating multi-block consolidation coordination.")]
    public static partial void SessionBoundaryTriggered(this ILogger logger, string sessionId);

    [LoggerMessage(
        EventId = 2005,
        Level = LogLevel.Information,
        Message = "Session {SessionId} consolidation completed successfully across Engram, Somatic, and Corpus.")]
    public static partial void SessionConsolidationCompleted(this ILogger logger, string sessionId);

    [LoggerMessage(
        EventId = 2006,
        Level = LogLevel.Error,
        Message = "Session {SessionId} consolidation failed during step {StepName}: {Error}")]
    public static partial void SessionConsolidationStepFailed(this ILogger logger, string sessionId, string stepName, string error);

    [LoggerMessage(
        EventId = 2007,
        Level = LogLevel.Information,
        Message = "Cross-store compliance erasure started across {StoreCount} stores with Trace {TraceId}.")]
    public static partial void ComplianceErasureStarted(this ILogger logger, int storeCount, string traceId);

    [LoggerMessage(
        EventId = 2008,
        Level = LogLevel.Warning,
        Message = "Compliance erasure failed for store {StoreName} with Trace {TraceId}: {Error}")]
    public static partial void ComplianceErasureStoreFailed(this ILogger logger, string storeName, string traceId, string error);

    [LoggerMessage(
        EventId = 2009,
        Level = LogLevel.Information,
        Message = "Cross-store compliance erasure completed across {StoreCount} stores with Trace {TraceId}.")]
    public static partial void ComplianceErasureCompleted(this ILogger logger, int storeCount, string traceId);

    [LoggerMessage(
        EventId = 2010,
        Level = LogLevel.Debug,
        Message = "Turn idempotency cache hit for TurnId {TurnId} in Session {SessionId}.")]
    public static partial void TurnIdempotencyHit(this ILogger logger, string turnId, string sessionId);

    [LoggerMessage(
        EventId = 2011,
        Level = LogLevel.Debug,
        Message = "Prepared structured output request for Session {SessionId} (TargetType: {TargetType}).")]
    public static partial void StructuredOutputPrepared(this ILogger logger, string sessionId, string targetType);

    [LoggerMessage(
        EventId = 2012,
        Level = LogLevel.Debug,
        Message = "Materialized structured output model for Session {SessionId} (TargetType: {TargetType}).")]
    public static partial void StructuredOutputMaterialized(this ILogger logger, string sessionId, string targetType);

    [LoggerMessage(
        EventId = 2013,
        Level = LogLevel.Warning,
        Message = "Structured output processing failed for Session {SessionId} with error code {ErrorCode}.")]
    public static partial void StructuredOutputFailed(this ILogger logger, string sessionId, string errorCode);
}
