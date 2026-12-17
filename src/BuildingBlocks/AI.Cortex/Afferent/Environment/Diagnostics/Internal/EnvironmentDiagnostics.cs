using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Environment.Diagnostics.Internal;

[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class EnvironmentDiagnostics
{
    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.Environment + 1,
        Level = LogLevel.Warning,
        Message = "Failed to capture environment perception with error code {ErrorCode}.")]
    public static partial void PerceptionCaptureFailed(ILogger logger, string errorCode);
}
