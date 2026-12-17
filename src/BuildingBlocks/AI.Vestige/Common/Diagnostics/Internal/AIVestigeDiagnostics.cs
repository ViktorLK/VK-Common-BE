using System;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.Common.Diagnostics.Internal;

[VKBlockDiagnostics<VKAIVestigeBlock>]
internal static partial class AIVestigeDiagnostics
{
    private static readonly Counter<long> _enqueuedCounter;
    private static readonly Counter<long> _droppedCounter;
    private static readonly Counter<long> _writtenCounter;
    private static readonly Counter<long> _writeFailuresCounter;
    private static readonly UpDownCounter<long> _queueDepthCounter;
    private static readonly Histogram<double> _queueUtilizationHistogram;
    private static readonly Histogram<int> _batchSizeHistogram;
    private static readonly Histogram<double> _batchWriteDurationHistogram;
    private static readonly Counter<long> _redactionFailuresCounter;
    private static readonly Counter<long> _retentionDeletedCounter;

    static AIVestigeDiagnostics()
    {
        _enqueuedCounter = Meter.CreateCounter<long>(
            VKAIVestigeDiagnosticsConstants.Metrics.EnqueuedTotal,
            "records",
            "Total AI.Vestige audit records enqueued");

        _droppedCounter = Meter.CreateCounter<long>(
            VKAIVestigeDiagnosticsConstants.Metrics.DroppedTotal,
            "records",
            "Total AI.Vestige audit records dropped due to queue saturation");

        _writtenCounter = Meter.CreateCounter<long>(
            VKAIVestigeDiagnosticsConstants.Metrics.WrittenTotal,
            "records",
            "Total AI.Vestige audit records persisted");

        _writeFailuresCounter = Meter.CreateCounter<long>(
            VKAIVestigeDiagnosticsConstants.Metrics.WriteFailuresTotal,
            "batches",
            "Total AI.Vestige audit batch write failures");

        _queueDepthCounter = Meter.CreateUpDownCounter<long>(
            VKAIVestigeDiagnosticsConstants.Metrics.QueueDepth,
            "records",
            "Current approximate depth of the AI.Vestige bounded capture queue");

        _queueUtilizationHistogram = Meter.CreateHistogram<double>(
            VKAIVestigeDiagnosticsConstants.Metrics.QueueUtilization,
            "ratio",
            "Observed utilization ratio (0.0-1.0) of the AI.Vestige bounded capture queue");

        _batchSizeHistogram = Meter.CreateHistogram<int>(
            VKAIVestigeDiagnosticsConstants.Metrics.BatchSize,
            "records",
            "Distribution of AI.Vestige flushed batch sizes");

        _batchWriteDurationHistogram = Meter.CreateHistogram<double>(
            VKAIVestigeDiagnosticsConstants.Metrics.BatchWriteDuration,
            "ms",
            "Duration of AI.Vestige audit batch writes in milliseconds");

        _redactionFailuresCounter = Meter.CreateCounter<long>(
            VKAIVestigeDiagnosticsConstants.Metrics.RedactionFailuresTotal,
            "records",
            "Total AI.Vestige audit payload redaction failures");

        _retentionDeletedCounter = Meter.CreateCounter<long>(
            VKAIVestigeDiagnosticsConstants.Metrics.RetentionDeletedTotal,
            "records",
            "Total expired AI.Vestige audit records and payloads deleted by retention cleanup");
    }

    internal static string GetTraceId() => Activity.Current?.TraceId.ToString() ?? "none";

    internal static void RecordEnqueued(VKAIAuditOrigin origin, VKAIAuditRecordKind kind, VKAIAuditCaptureLevel level)
    {
        _enqueuedCounter.Add(1, new TagList
        {
            { VKAIVestigeDiagnosticsConstants.Tags.Origin, origin.ToString() },
            { VKAIVestigeDiagnosticsConstants.Tags.RecordKind, kind.ToString() },
            { VKAIVestigeDiagnosticsConstants.Tags.CaptureLevel, level.ToString() }
        });
        _queueDepthCounter.Add(1);
    }

    internal static void RecordDropped(string dropPolicy)
    {
        _droppedCounter.Add(1, new TagList
        {
            { VKAIVestigeDiagnosticsConstants.Tags.DropPolicy, dropPolicy }
        });
    }

    internal static void RecordDequeued(int count)
    {
        if (count > 0)
        {
            _queueDepthCounter.Add(-count);
        }
    }

    internal static void RecordBatchWritten(int count, double durationMs)
    {
        _writtenCounter.Add(count);
        _batchSizeHistogram.Record(count);
        _batchWriteDurationHistogram.Record(durationMs);
    }

    internal static void RecordBatchWriteFailed(double durationMs)
    {
        _writeFailuresCounter.Add(1);
        _batchWriteDurationHistogram.Record(durationMs);
    }

    internal static void RecordQueueUtilization(double utilization)
    {
        _queueUtilizationHistogram.Record(utilization);
    }

    internal static void RecordRedactionFailed(string errorCode)
    {
        _redactionFailuresCounter.Add(1, new TagList
        {
            { VKAIVestigeDiagnosticsConstants.Tags.ErrorCode, errorCode }
        });
    }

    internal static void RecordRetentionDeleted(int payloadsDeleted, int recordsDeleted)
    {
        if (payloadsDeleted > 0)
        {
            _retentionDeletedCounter.Add(payloadsDeleted, new TagList
            {
                { VKAIVestigeDiagnosticsConstants.Tags.RetentionTarget, "payloads" }
            });
        }

        if (recordsDeleted > 0)
        {
            _retentionDeletedCounter.Add(recordsDeleted, new TagList
            {
                { VKAIVestigeDiagnosticsConstants.Tags.RetentionTarget, "records" }
            });
        }
    }

    [LoggerMessage(
        EventId = 83001,
        Level = LogLevel.Warning,
        Message = "AI.Vestige capture queue saturated; dropped audit record {AuditId} under policy {DropPolicy}. TraceId: {TraceId}")]
    public static partial void QueueSaturated(
        this ILogger logger,
        Guid auditId,
        string dropPolicy,
        string traceId);

    [LoggerMessage(
        EventId = 83002,
        Level = LogLevel.Error,
        Message = "AI.Vestige failed to write audit batch of {BatchSize} record(s) with error {ErrorCode} in {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void BatchWriteFailed(
        this ILogger logger,
        int batchSize,
        string errorCode,
        double durationMs,
        string traceId);

    [LoggerMessage(
        EventId = 83003,
        Level = LogLevel.Error,
        Message = "AI.Vestige encountered an unexpected exception while flushing {BatchSize} audit record(s). TraceId: {TraceId}")]
    public static partial void BatchWriteException(
        this ILogger logger,
        Exception exception,
        int batchSize,
        string traceId);

    [LoggerMessage(
        EventId = 83004,
        Level = LogLevel.Debug,
        Message = "AI.Vestige flushed {BatchSize} audit record(s) in {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void BatchFlushed(
        this ILogger logger,
        int batchSize,
        double durationMs,
        string traceId);

    [LoggerMessage(
        EventId = 83005,
        Level = LogLevel.Warning,
        Message = "AI.Vestige redaction failed for audit record {AuditId} with error {ErrorCode}; payload was dropped and metadata retained. TraceId: {TraceId}")]
    public static partial void RedactionFailed(
        this ILogger logger,
        Guid auditId,
        string errorCode,
        string traceId);

    [LoggerMessage(
        EventId = 83006,
        Level = LogLevel.Information,
        Message = "AI.Vestige retention cleanup deleted {PayloadsDeleted} payload(s) and {RecordsDeleted} metadata record(s). TraceId: {TraceId}")]
    public static partial void RetentionCleanupCompleted(
        this ILogger logger,
        int payloadsDeleted,
        int recordsDeleted,
        string traceId);

    [LoggerMessage(
        EventId = 83007,
        Level = LogLevel.Warning,
        Message = "AI.Vestige retention cleanup failed for {Target} with error {ErrorCode}. TraceId: {TraceId}")]
    public static partial void RetentionCleanupFailed(
        this ILogger logger,
        string target,
        string errorCode,
        string traceId);

    [LoggerMessage(
        EventId = 83008,
        Level = LogLevel.Error,
        Message = "AI.Vestige retention cleanup encountered an unexpected exception. TraceId: {TraceId}")]
    public static partial void RetentionCleanupException(
        this ILogger logger,
        Exception exception,
        string traceId);
}
