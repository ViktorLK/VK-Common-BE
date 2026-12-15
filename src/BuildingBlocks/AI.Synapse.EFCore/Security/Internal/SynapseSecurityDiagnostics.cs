using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.EFCore.Security.Internal;

// [OR.01] [BB.04] High-performance structured logging and metrics
[ExcludeFromCodeCoverage(Justification = "Source-generated diagnostics logger declarations containing no business logic.")]
[VKBlockDiagnostics<VKAISynapseEFCoreBlock>]
internal static partial class SynapseSecurityDiagnostics
{
    [LoggerMessage(
        EventId = 8601,
        Level = LogLevel.Error,
        Message = "Failed to unprotect BYOK API key for AI connection {ConnectionId}.")]
    internal static partial void LogCredentialUnprotectFailed(this ILogger logger, Exception exception, Guid connectionId);

    [LoggerMessage(
        EventId = 8602,
        Level = LogLevel.Error,
        Message = "Failed to resolve BYOK API key for AI connection {ConnectionId} due to persistence error.")]
    internal static partial void LogCredentialResolveError(this ILogger logger, Exception exception, Guid connectionId);

    [VKMetricHistogram("vk.ai.synapse.efcore.credential.duration", Unit = "ms", Description = "Duration of EFCore credential resolution operations in milliseconds.")]
    public static partial void RecordCredentialOperation(double durationMs, [VKMetricTag("operation")] string operation, [VKMetricTag("success")] bool success);

    [VKMetricCounter("vk.ai.synapse.efcore.credential.errors", Unit = "errors", Description = "Total number of EFCore credential resolution errors.")]
    public static partial void RecordCredentialError([VKMetricTag("operation")] string operation);
}
