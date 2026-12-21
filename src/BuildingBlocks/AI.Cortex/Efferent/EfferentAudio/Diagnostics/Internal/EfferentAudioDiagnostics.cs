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

    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.EfferentAudio + 2,
        Level = LogLevel.Information,
        Message = "Efferent audio synthesis completed in {DurationMs:F1}ms (Chars={CharCount}, Bytes={ByteCount}, Segments={SegmentCount}).")]
    public static partial void SynthesisCompleted(ILogger logger, double durationMs, int charCount, int byteCount, int segmentCount);
}
