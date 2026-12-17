namespace VK.Blocks.AI;

/// <summary>
/// Indicates whether audit payload content is stored inline or referenced externally.
/// </summary>
public enum VKAIAuditPayloadStorageMode : byte
{
    Inline = 0,
    BlobRef = 1
}
