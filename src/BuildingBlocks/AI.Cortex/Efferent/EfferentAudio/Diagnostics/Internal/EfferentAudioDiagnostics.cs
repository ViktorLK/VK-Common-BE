using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Common.Diagnostics;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.EfferentAudio.Diagnostics.Internal;

[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class EfferentAudioDiagnostics
{
    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.EfferentAudio + 1,
        Level = LogLevel.Warning,
        Message = "TTS synthesis failed in Efferent pipeline with error code {ErrorCode}.")]
    public static partial void SynthesisFailed(ILogger logger, string errorCode);
}
