using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentAudio.Internal;

internal static class AfferentAudioErrors
{
    public static readonly VKError AudioUnreadable = VKError.Validation(
        "Afferent.AfferentAudio.AudioUnreadable",
        "The provided audio stream is not readable.");

    public static readonly VKError AudioEmpty = VKError.Validation(
        "Afferent.AfferentAudio.AudioEmpty",
        "The provided audio stream is empty.");

    public static readonly VKError AudioTooLarge = VKError.Validation(
        "Afferent.AfferentAudio.AudioTooLarge",
        "The provided audio stream exceeds the maximum allowed byte size.");

    public static readonly VKError AudioTooLong = VKError.Validation(
        "Afferent.AfferentAudio.AudioTooLong",
        "The provided audio exceeds the maximum allowed duration.");

    public static readonly VKError EmptyTranscript = VKError.Validation(
        "Afferent.AfferentAudio.EmptyTranscript",
        "Audio transcription produced empty or silent text.");

    public static readonly VKError TranscriptionFailed = VKError.Failure(
        "Afferent.AfferentAudio.TranscriptionFailed",
        "Failed to transcribe the audio input to text.");
}
