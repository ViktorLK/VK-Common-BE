using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentAudio.Internal;

internal static class AfferentAudioErrors
{
    public static readonly VKError AudioTooLong = VKError.Validation(
        "Afferent.AfferentAudio.AudioTooLong",
        "The provided audio exceeds the maximum allowed duration.");

    public static readonly VKError TranscriptionFailed = VKError.Failure(
        "Afferent.AfferentAudio.TranscriptionFailed",
        "Failed to transcribe the audio input to text.");
}
