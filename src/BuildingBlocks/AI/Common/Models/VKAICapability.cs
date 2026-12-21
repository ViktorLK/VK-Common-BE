namespace VK.Blocks.AI;

/// <summary>
/// Identifies a logical AI capability slot (modality) that can be independently bound to a provider connection and model.
/// </summary>
public enum VKAICapability : byte
{
    /// <summary>Text/multimodal chat completion.</summary>
    Chat = 0,

    /// <summary>Speech-to-text transcription.</summary>
    Stt = 1,

    /// <summary>Text-to-speech synthesis.</summary>
    Tts = 2,

    /// <summary>Vector embedding generation.</summary>
    Embedding = 3,

    /// <summary>Image generation.</summary>
    Image = 4
}
