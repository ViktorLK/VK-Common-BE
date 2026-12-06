namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Defines the chunk type for incremental streaming parsing.
/// </summary>
public enum VKStreamingChunkType : byte
{
    TextPart = 0,
    DeltaPart = 1,
    ThinkingPart = 2
}
