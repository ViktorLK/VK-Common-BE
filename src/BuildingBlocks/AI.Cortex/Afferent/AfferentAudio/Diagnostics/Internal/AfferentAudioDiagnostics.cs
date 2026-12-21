using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Common.Diagnostics;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentAudio.Diagnostics.Internal;

[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class AfferentAudioDiagnostics
{
    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.AfferentAudio + 1,
        Level = LogLevel.Information,
        Message = "Afferent audio transcription completed in {DurationMs:F1}ms (Chars={CharCount}, Segments={SegmentCount}).")]
    public static partial void TranscriptionCompleted(ILogger logger, double durationMs, int charCount, int segmentCount);

    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.AfferentAudio + 2,
        Level = LogLevel.Warning,
        Message = "Afferent audio transcription failed with error code {ErrorCode}.")]
    public static partial void TranscriptionFailed(ILogger logger, string errorCode);

    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.AfferentAudio + 3,
        Level = LogLevel.Debug,
        Message = "Afferent audio transcription returned an empty transcript.")]
    public static partial void EmptyTranscriptReceived(ILogger logger);
}
