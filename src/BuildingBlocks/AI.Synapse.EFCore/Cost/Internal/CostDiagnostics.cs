using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.EFCore.Cost.Internal;

// [OR.01] [BB.04] High-performance structured logging and metrics
[ExcludeFromCodeCoverage(Justification = "Source-generated diagnostics logger declarations containing no business logic.")]
[VKBlockDiagnostics<VKAISynapseEFCoreBlock>]
internal static partial class CostDiagnostics
{
    [LoggerMessage(
        EventId = 8621,
        Level = LogLevel.Warning,
        Message = "Skipped cost ledger operation '{Operation}' because tenant context is not resolved.")]
    internal static partial void LogCostUnresolvedTenant(this ILogger logger, string operation);

    [LoggerMessage(
        EventId = 8622,
        Level = LogLevel.Error,
        Message = "Failed to execute cost ledger operation '{Operation}' for scope '{ScopeKey}'.")]
    internal static partial void LogCostOperationError(this ILogger logger, Exception exception, string operation, string scopeKey);

    [VKMetricHistogram("vk.ai.synapse.efcore.cost.duration", Unit = "ms", Description = "Duration of EFCore AI cost ledger operations in milliseconds.")]
    public static partial void RecordCostOperation(double durationMs, [VKMetricTag("operation")] string operation, [VKMetricTag("success")] bool success);

    [VKMetricCounter("vk.ai.synapse.efcore.cost.errors", Unit = "errors", Description = "Total number of EFCore AI cost ledger errors.")]
    public static partial void RecordCostError([VKMetricTag("operation")] string operation);
}
