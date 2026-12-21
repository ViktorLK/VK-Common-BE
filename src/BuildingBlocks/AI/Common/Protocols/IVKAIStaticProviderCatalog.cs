namespace VK.Blocks.AI;

/// <summary>
/// Optional read-only probe implemented by static configuration hosts (such as <c>VK.Blocks.AI.MEAI</c>)
/// so capability availability services can detect statically configured providers without taking a direct assembly dependency.
/// </summary>
public interface IVKAIStaticProviderCatalog
{
    /// <summary>
    /// Returns <see langword="true"/> when at least one static provider entry of type <paramref name="provider"/>
    /// has usable credentials or endpoint configured.
    /// </summary>
    bool HasStaticProviderCredentials(VKAIProviderType provider);

    /// <summary>
    /// Attempts to resolve the default statically configured Chat provider and model ID when usable credentials exist.
    /// </summary>
    bool TryResolveDefaultStaticChatProvider(out VKAIProviderType provider, out string? modelId);
}
