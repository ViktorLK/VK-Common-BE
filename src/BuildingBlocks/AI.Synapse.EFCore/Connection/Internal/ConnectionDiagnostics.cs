using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.EFCore.Connection.Internal;

// [OR.01] [BB.04] High-performance structured logging and metrics
[ExcludeFromCodeCoverage(Justification = "Source-generated diagnostics logger declarations containing no business logic.")]
[VKBlockDiagnostics<VKAISynapseEFCoreBlock>]
internal static partial class ConnectionDiagnostics
{
    [LoggerMessage(
        EventId = 8611,
        Level = LogLevel.Error,
        Message = "Failed to load AI connections from EFCore store.")]
    internal static partial void LogGetConnectionListError(this ILogger logger, Exception exception);

    [LoggerMessage(
        EventId = 8612,
        Level = LogLevel.Error,
        Message = "AI connection {ConnectionId} has invalid or unknown provider '{Provider}'.")]
    internal static partial void LogInvalidConnectionProvider(this ILogger logger, Guid connectionId, string? provider);

    [LoggerMessage(
        EventId = 8613,
        Level = LogLevel.Warning,
        Message = "Multiple default AI connections ({DefaultCount}) found for active tenant; ordering by latest timestamp.")]
    internal static partial void LogMultipleDefaultConnections(this ILogger logger, int defaultCount);

    [VKMetricHistogram("vk.ai.synapse.efcore.connection.duration", Unit = "ms", Description = "Duration of EFCore AI connection store operations in milliseconds.")]
    public static partial void RecordConnectionOperation(double durationMs, [VKMetricTag("operation")] string operation, [VKMetricTag("success")] bool success);

    [VKMetricCounter("vk.ai.synapse.efcore.connection.errors", Unit = "errors", Description = "Total number of EFCore AI connection store errors.")]
    public static partial void RecordConnectionError([VKMetricTag("operation")] string operation);
}
