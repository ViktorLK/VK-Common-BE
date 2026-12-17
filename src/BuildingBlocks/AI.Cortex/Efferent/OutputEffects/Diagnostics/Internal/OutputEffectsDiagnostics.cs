using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Common.Diagnostics;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.OutputEffects.Diagnostics.Internal;

[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class OutputEffectsDiagnostics
{
    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.OutputEffects + 1,
        Level = LogLevel.Debug,
        Message = "Skipping output effects dispatch because execution is running in weave-only or sandbox mode.")]
    public static partial void SkippedInNonMutatingMode(ILogger logger);

    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.OutputEffects + 2,
        Level = LogLevel.Warning,
        Message = "Output effect handler {HandlerType} failed with error code {ErrorCode}.")]
    public static partial void HandlerFailed(ILogger logger, string handlerType, string errorCode);

    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.OutputEffects + 3,
        Level = LogLevel.Information,
        Message = "Dispatched output effects for model {ModelType} across {HandlerCount} handler(s).")]
    public static partial void EffectsDispatched(ILogger logger, string modelType, int handlerCount);
}
