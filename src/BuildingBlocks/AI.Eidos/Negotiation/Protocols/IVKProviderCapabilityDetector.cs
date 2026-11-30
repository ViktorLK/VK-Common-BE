namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Resolves three-state model capabilities for Eidos output negotiation via <see cref="IVKAIModelCatalog"/> and explicit overrides ([AIB-04]).
/// </summary>
public interface IVKProviderCapabilityDetector
{
    VKAIEidosProviderCapabilities DetectCapabilities(VKAIProviderType? provider, string? modelId);
}
