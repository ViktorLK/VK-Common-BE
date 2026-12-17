using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentSensors.Diagnostics.Internal;

[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class AfferentSensorsDiagnostics
{
    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.AfferentSensors + 1,
        Level = LogLevel.Warning,
        Message = "Failed to consume system events with error code {ErrorCode}.")]
    public static partial void EventConsumptionFailed(ILogger logger, string errorCode);
}
