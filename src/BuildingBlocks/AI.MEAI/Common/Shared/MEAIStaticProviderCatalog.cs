using System;
using System.Linq;

namespace VK.Blocks.AI.MEAI.Common.Shared;

/// <summary>
/// Exposes statically configured <see cref="VKAIMEAIOptions.ProviderSettings"/> through
/// <see cref="IVKAIStaticProviderCatalog"/> without coupling Synapse to MEAI.
/// </summary>
internal sealed class MEAIStaticProviderCatalog(VKAIMEAIOptions? options = null) : IVKAIStaticProviderCatalog
{
    private readonly VKAIMEAIOptions? _options = options;

    public bool HasStaticProviderCredentials(VKAIProviderType provider)
    {
        if (_options is null || _options.ProviderSettings.Count == 0)
        {
            return false;
        }

        return _options.ProviderSettings.Values.Any(s => s.Provider == provider && HasCredentials(s));
    }

    public bool TryResolveDefaultStaticChatProvider(out VKAIProviderType provider, out string? modelId)
    {
        provider = default;
        modelId = null;

        if (_options is null || _options.ProviderSettings.Count == 0)
        {
            return false;
        }

        VKAIMEAIProviderSettings? candidate = null;
        if (!string.IsNullOrWhiteSpace(_options.DefaultProvider) &&
            _options.ProviderSettings.TryGetValue(_options.DefaultProvider, out var byKey))
        {
            candidate = byKey;
        }
        else if (!string.IsNullOrWhiteSpace(_options.DefaultProvider) &&
                 Enum.TryParse<VKAIProviderType>(_options.DefaultProvider, ignoreCase: true, out var defaultEnum))
        {
            candidate = _options.ProviderSettings.Values.FirstOrDefault(s => s.Provider == defaultEnum);
        }

        candidate ??= _options.ProviderSettings.Values.FirstOrDefault();
        if (candidate is null || !HasCredentials(candidate))
        {
            return false;
        }

        provider = candidate.Provider;
        modelId = candidate.ChatModelId;
        return true;
    }

    private static bool HasCredentials(VKAIMEAIProviderSettings settings)
    {
        if (settings.Provider != VKAIProviderType.Ollama)
        {
            return settings.ApiKey.HasValue &&
                   !settings.ApiKey.Value.IsEmpty &&
                   !string.IsNullOrWhiteSpace(settings.ApiKey.Value.Reveal());
        }

        return !string.IsNullOrWhiteSpace(settings.Endpoint);
    }
}
