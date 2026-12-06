using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Negotiation.Internal;

/// <summary>
/// Catalog-backed capability detector resolving three-state model facts without model-name heuristics ([AIB-04]).
/// </summary>
internal sealed class DefaultProviderCapabilityDetector(
    IVKAIModelCatalog modelCatalog,
    VKNegotiationOptions options) : IVKProviderCapabilityDetector
{
    private readonly IVKAIModelCatalog _modelCatalog = VKGuard.NotNull(modelCatalog);
    private readonly VKNegotiationOptions _options = VKGuard.NotNull(options);

    public VKNegotiationCapabilities DetectCapabilities(VKAIProviderType? provider, string? modelId)
    {
        var normalizedModelId = modelId ?? string.Empty;

        // 1. Check explicit user overrides
        if (provider.HasValue && !string.IsNullOrWhiteSpace(normalizedModelId))
        {
            var specificKey = $"{provider.Value}:{normalizedModelId}";
            if (_options.ProviderCapabilitiesOverrides.TryGetValue(specificKey, out var specificOverride))
            {
                return specificOverride;
            }
        }

        if (provider.HasValue)
        {
            var providerKey = provider.Value.ToString();
            if (_options.ProviderCapabilitiesOverrides.TryGetValue(providerKey, out var providerOverride))
            {
                return providerOverride;
            }
        }

        // 2. Query authoritative static catalog (no prefix/substring guessing per AIB-04)
        if (provider.HasValue && !string.IsNullOrWhiteSpace(normalizedModelId))
        {
            var metadata = _modelCatalog.GetAIModelMetadata(provider.Value, normalizedModelId);
            if (metadata.IsKnown)
            {
                return new VKNegotiationCapabilities
                {
                    Provider = metadata.Provider,
                    ModelId = metadata.ModelId,
                    StructuredOutputCapability = metadata.StructuredOutputCapability
                };
            }
        }

        // 3. Unknown capability (callers must not treat Unknown as Unsupported)
        return new VKNegotiationCapabilities
        {
            Provider = provider,
            ModelId = normalizedModelId,
            StructuredOutputCapability = VKModelCapabilityState.Unknown
        };
    }
}
