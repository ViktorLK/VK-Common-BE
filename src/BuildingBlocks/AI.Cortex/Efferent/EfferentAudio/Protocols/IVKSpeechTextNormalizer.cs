namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Sanitizes and normalizes LLM-generated text into clean spoken prose suitable for TTS synthesis
/// (removing Markdown syntax, fenced code blocks, raw URLs, and optional stage directions).
/// </summary>
public interface IVKSpeechTextNormalizer
{
    /// <summary>
    /// Normalizes raw response text for speech synthesis according to the provided options.
    /// </summary>
    string Normalize(string rawText, VKEfferentAudioOptions options);
}
