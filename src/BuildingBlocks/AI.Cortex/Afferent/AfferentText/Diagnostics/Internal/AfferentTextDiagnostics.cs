using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentText.Diagnostics.Internal;

[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class AfferentTextDiagnostics
{
    [LoggerMessage(
        EventId = VKAfferentTextDiagnosticsConstants.TextPipelineStartedEventId,
        Level = LogLevel.Information,
        Message = "Ingress Text stage initiated for TenantId: {TenantId}, UserId: {UserId}.")]
    public static partial void TextPipelineStarted(ILogger logger, string tenantId, string userId);

    [LoggerMessage(
        EventId = VKAfferentTextDiagnosticsConstants.TextPipelineCompletedEventId,
        Level = LogLevel.Information,
        Message = "Ingress Text stage successfully completed. Original Length: {OriginalLength}, Processed Length: {ProcessedLength}.")]
    public static partial void TextPipelineCompleted(ILogger logger, int originalLength, int processedLength);
}
