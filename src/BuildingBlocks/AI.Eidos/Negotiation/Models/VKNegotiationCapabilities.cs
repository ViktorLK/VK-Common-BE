namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Three-state provider model capabilities consumed during Eidos expression negotiation ([AIB-04]).
/// </summary>
public sealed record VKNegotiationCapabilities
{
    public VKAIProviderType? Provider { get; init; }
    public required string ModelId { get; init; }
    public VKModelCapabilityState StructuredOutputCapability { get; init; } = VKModelCapabilityState.Unknown;
}
