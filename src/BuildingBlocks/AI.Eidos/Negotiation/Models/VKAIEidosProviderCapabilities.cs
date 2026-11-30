namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Three-state provider model capabilities consumed during Eidos expression negotiation ([AIB-04]).
/// </summary>
public sealed record VKAIEidosProviderCapabilities
{
    public VKAIProviderType? Provider { get; init; }
    public required string ModelId { get; init; }
    public VKModelCapabilityState StructuredOutputCapability { get; init; } = VKModelCapabilityState.Unknown;
    public VKModelCapabilityState ToolsCapability { get; init; } = VKModelCapabilityState.Unknown;
}
