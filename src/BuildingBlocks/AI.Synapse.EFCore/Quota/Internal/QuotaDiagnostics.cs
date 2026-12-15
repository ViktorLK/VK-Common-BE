using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.EFCore.Quota.Internal;

// [OR.01] [BB.04] High-performance structured logging and metrics
[ExcludeFromCodeCoverage(Justification = "Source-generated diagnostics logger declarations containing no business logic.")]
[VKBlockDiagnostics<VKAISynapseEFCoreBlock>]
internal static partial class QuotaDiagnostics
{
    [LoggerMessage(
        EventId = 8631,
        Level = LogLevel.Warning,
        Message = "Skipped cumulative quota operation '{Operation}' because tenant context is not resolved.")]
    internal static partial void LogQuotaUnresolvedTenant(this ILogger logger, string operation);

    [LoggerMessage(
        EventId = 8632,
        Level = LogLevel.Error,
        Message = "Failed to execute cumulative quota operation '{Operation}' for scope '{ScopeKey}'.")]
    internal static partial void LogQuotaOperationError(this ILogger logger, Exception exception, string operation, string scopeKey);

    [VKMetricHistogram("vk.ai.synapse.efcore.quota.duration", Unit = "ms", Description = "Duration of EFCore AI cumulative quota operations in milliseconds.")]
    public static partial void RecordQuotaOperation(double durationMs, [VKMetricTag("operation")] string operation, [VKMetricTag("success")] bool success);

    [VKMetricCounter("vk.ai.synapse.efcore.quota.errors", Unit = "errors", Description = "Total number of EFCore AI cumulative quota errors.")]
    public static partial void RecordQuotaError([VKMetricTag("operation")] string operation);
}
