using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.Messaging.AzureServiceBus.Common.Diagnostics.Internal;

/// <summary>
/// Structured source-generated diagnostics and logging for Messaging.AzureServiceBus building block.
/// Follows OR.01, BB.04.
/// </summary>
[VKBlockDiagnostics<VKMessagingAzureServiceBusBlock>]
internal static partial class MessagingAzureServiceBusDiagnostics
{
    [LoggerMessage(
        EventId = 3001,
        Level = LogLevel.Information,
        Message = "Message published to ServiceBus Topic {Topic} with MessageId {MessageId} and Trace {TraceId}.")]
    public static partial void MessagePublished(this ILogger logger, string topic, string messageId, string traceId);

    [LoggerMessage(
        EventId = 3002,
        Level = LogLevel.Error,
        Message = "Failed to publish message to ServiceBus Topic {Topic} with MessageId {MessageId} and Trace {TraceId}: {Error}")]
    public static partial void MessagePublishFailed(this ILogger logger, string topic, string messageId, string traceId, string error);

    [LoggerMessage(
        EventId = 3003,
        Level = LogLevel.Information,
        Message = "Message processing completed for MessageId {MessageId} and Trace {TraceId}.")]
    public static partial void MessageProcessed(this ILogger logger, string messageId, string traceId);

    [LoggerMessage(
        EventId = 3004,
        Level = LogLevel.Error,
        Message = "Message processing failed for MessageId {MessageId} and Trace {TraceId}: {Error}")]
    public static partial void MessageProcessingFailed(this ILogger logger, string messageId, string traceId, string error);
}

