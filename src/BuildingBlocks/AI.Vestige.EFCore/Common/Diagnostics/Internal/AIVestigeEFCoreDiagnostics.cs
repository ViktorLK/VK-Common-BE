using System;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.EFCore.Common.Diagnostics.Internal;

[VKBlockDiagnostics<VKAIVestigeEFCoreBlock>]
internal static partial class AIVestigeEFCoreDiagnostics
{
    internal static string GetTraceId() => Activity.Current?.TraceId.ToString() ?? "none";

    [LoggerMessage(
        EventId = 83101,
        Level = LogLevel.Error,
        Message = "AI.Vestige.EFCore failed to persist batch of {RecordCount} record(s) and {PayloadCount} payload(s). TraceId: {TraceId}")]
    public static partial void WriteBatchError(
        this ILogger logger,
        Exception exception,
        int recordCount,
        int payloadCount,
        string traceId);

    [LoggerMessage(
        EventId = 83102,
        Level = LogLevel.Error,
        Message = "AI.Vestige.EFCore failed to delete expired {Target} batch before {CutoffUtc}. TraceId: {TraceId}")]
    public static partial void DeleteExpiredError(
        this ILogger logger,
        Exception exception,
        string target,
        DateTimeOffset cutoffUtc,
        string traceId);

    [LoggerMessage(
        EventId = 83103,
        Level = LogLevel.Error,
        Message = "AI.Vestige.EFCore failed to query audit records for tenant {TenantId}. TraceId: {TraceId}")]
    public static partial void QueryError(
        this ILogger logger,
        Exception exception,
        string tenantId,
        string traceId);

    [LoggerMessage(
        EventId = 83104,
        Level = LogLevel.Error,
        Message = "AI.Vestige.EFCore failed to load payload for audit record {AuditId} in tenant {TenantId}. TraceId: {TraceId}")]
    public static partial void GetPayloadError(
        this ILogger logger,
        Exception exception,
        Guid auditId,
        string tenantId,
        string traceId);
}
