using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using VK.Blocks.AI.MEAI.Chat.Internal;
using VK.Blocks.AI.MEAI.Common.DependencyInjection.Internal;
using VK.Blocks.AI.MEAI.Common.Shared;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.MEAI;

/// <summary>
/// Architectural marker and entry point for the VK.Blocks.AI.MEAI building block.
/// Adheres to BB.02, BB.03, AP.02, and AP.06.
/// </summary>
// [SG Marker]
[ExcludeFromCodeCoverage(Justification = "Marker type used for dependency resolution and metadata; contains no business logic.")]
[VKBlockMarker(Dependencies = [typeof(VKAIBlock), typeof(VKResilienceBlock)])]
public sealed partial class VKAIMEAIBlock
{
    // [SG Hook]
    static partial void RegisterBlockCustom(IVKAIMEAIBuilder builder)
    {
        var services = builder.Services;

        // 0. Startup validator for MEAI options & chain settings
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<VKAIMEAIOptions>, MEAIStartupValidator>());

        // 1. TimeProvider singleton default (CS.06)
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IVKAIStaticProviderCatalog, MEAIStaticProviderCatalog>();

        // 2. Resilient HttpClient for AI transport with per-provider transport resilience pipeline isolation (OWN-TRANSPORT-RESILIENCE, MEA-06)
        ConfigureResilientHttpClient(services, VKAIMEAIDiagnosticsConstants.HttpClientName, provider: null);
        foreach (var providerType in Enum.GetValues<VKAIProviderType>())
        {
            var clientName = VKAIMEAIDiagnosticsConstants.GetHttpClientName(providerType);
            if (providerType == VKAIProviderType.GptSoVits)
            {
                // Local GPT-SoVITS synthesis runs up to 60s and should not be cancelled by the 8s chat-turn retry pipeline.
                services.AddHttpClient(clientName, static client => client.Timeout = TimeSpan.FromSeconds(60));
                continue;
            }

            ConfigureResilientHttpClient(services, clientName, providerType);
        }
    }

    internal static void EnsureChatClientRegistered(IServiceCollection services)
        => TryAddDefaultAndKeyedClient<IChatClient>(
            services,
            static (providerOptions, options, sp) => AIMEAIClientFactory.CreateChatClient(providerOptions, options.ChainSettings, sp));

    internal static void TryAddDefaultAndKeyedClient<TClient>(
        IServiceCollection services,
        Func<VKAIMEAIProviderSettings, VKAIMEAIOptions, IServiceProvider, TClient> factory)
        where TClient : class
    {
        services.TryAddSingleton<MEAIClientRegistry<TClient>>();

        services.TryAddSingleton(sp =>
        {
            var options = sp.GetRequiredService<VKAIMEAIOptions>();
            var (canonicalKey, providerOptions) = ResolveCanonicalProviderOptions(options, null);
            var registry = sp.GetRequiredService<MEAIClientRegistry<TClient>>();
            return registry.GetOrAdd(canonicalKey, () => factory(providerOptions, options, sp));
        });

        services.TryAddKeyedSingleton<TClient>(KeyedService.AnyKey, (sp, key) =>
        {
            var options = sp.GetRequiredService<VKAIMEAIOptions>();
            var (canonicalKey, providerOptions) = ResolveCanonicalProviderOptions(options, key);
            var registry = sp.GetRequiredService<MEAIClientRegistry<TClient>>();
            return registry.GetOrAdd(canonicalKey, () => factory(providerOptions, options, sp));
        });
    }

    private static void ConfigureResilientHttpClient(IServiceCollection services, string clientName, VKAIProviderType? provider)
    {
        // [OR.03]
        services.AddHttpClient(clientName)
            .AddHttpMessageHandler(sp => new AIMEAITransportResilienceHandler(clientName, sp, provider));
    }

    internal static void ReplaceContractFallbackOrAdd<TInterface, TImplementation>(
        IServiceCollection services,
        ServiceLifetime lifetime)
        where TInterface : class
        where TImplementation : class, TInterface
    {
        var descriptor = System.Linq.Enumerable.FirstOrDefault(services, s => s.ServiceType == typeof(TInterface));
        if (descriptor is null)
        {
            services.Add(ServiceDescriptor.Describe(typeof(TInterface), typeof(TImplementation), lifetime));
            return;
        }

        // [ARCH-05] [AP.06] Replace only Fallback-tier defaults owned by the VK.Blocks.AI contract assembly;
        // preserve any host-registered custom implementation regardless of registration order.
        if (descriptor.ImplementationType?.Assembly == typeof(VKAIBlock).Assembly)
        {
            services.Replace(ServiceDescriptor.Describe(typeof(TInterface), typeof(TImplementation), lifetime));
        }
    }

    internal static VKAIMEAIProviderSettings ResolveProviderOptions(VKAIMEAIOptions options, object? serviceKey)
        => ResolveCanonicalProviderOptions(options, serviceKey).Settings;

    internal static (string CanonicalKey, VKAIMEAIProviderSettings Settings) ResolveCanonicalProviderOptions(
        VKAIMEAIOptions options,
        object? serviceKey)
    {
        VKGuard.NotNull(options);

        if (options.ProviderSettings.Count == 0)
        {
            throw new InvalidOperationException("No AI providers configured in VKAIMEAIOptions.Providers.");
        }

        if (serviceKey is not null)
        {
            // 1. Direct key match (e.g. "default", "ollama", "azure")
            var keyStr = serviceKey.ToString();
            if (!string.IsNullOrWhiteSpace(keyStr) && options.ProviderSettings.TryGetValue(keyStr, out var directMatch))
            {
                return (keyStr, directMatch);
            }

            // 2. VKAIProviderType enum match (prefer DefaultProvider when multiple entries share the same provider type)
            VKAIProviderType? targetType = serviceKey is VKAIProviderType pt ? pt :
                (Enum.TryParse<VKAIProviderType>(keyStr, ignoreCase: true, out var parsed) ? parsed : null);

            if (targetType.HasValue)
            {
                if (!string.IsNullOrWhiteSpace(options.DefaultProvider) &&
                    options.ProviderSettings.TryGetValue(options.DefaultProvider, out var defaultTypeMatch) &&
                    defaultTypeMatch.Provider == targetType.Value)
                {
                    return (options.DefaultProvider, defaultTypeMatch);
                }

                foreach (var (key, provOpt) in options.ProviderSettings)
                {
                    if (provOpt.Provider == targetType.Value)
                    {
                        return (key, provOpt);
                    }
                }
            }

            throw new NotSupportedException(
                $"AI provider '{serviceKey}' is not configured in VKAIMEAIOptions.ProviderSettings.");
        }

        // 3. Fallback to DefaultProvider only when no explicit serviceKey was requested.
        if (options.ProviderSettings.TryGetValue(options.DefaultProvider, out var defaultOpt))
        {
            return (options.DefaultProvider, defaultOpt);
        }

        // 4. First configured provider
        var first = System.Linq.Enumerable.First(options.ProviderSettings);
        return (first.Key, first.Value);
    }

    // [SG Hook]
    static partial void ValidateBlockCustom(VKAIMEAIOptions options, System.Collections.Generic.List<string> failures)
    {
        if (options.ChainSettings.EnableTokenGovernance && options.ChainSettings.MaxContextTokens <= 0)
        {
            failures.Add("VKAIMEAIOptions.ChainSettings.MaxContextTokens must be greater than 0 when EnableTokenGovernance is true.");
        }

        if (options.ProviderSettings.Count > 0 && !options.ProviderSettings.ContainsKey(options.DefaultProvider))
        {
            failures.Add($"Default provider '{options.DefaultProvider}' must be present in configured Providers dictionary.");
        }

        foreach (var (key, providerOpt) in options.ProviderSettings)
        {
            if (!Enum.IsDefined(typeof(VKAIProviderType), providerOpt.Provider))
            {
                failures.Add($"Provider '{key}' has an undefined provider type '{(int)providerOpt.Provider}'.");
            }

            if (providerOpt.Provider is VKAIProviderType.AzureOpenAI or VKAIProviderType.Ollama or VKAIProviderType.Custom &&
                string.IsNullOrWhiteSpace(providerOpt.Endpoint))
            {
                failures.Add($"Provider '{key}' configured as {providerOpt.Provider} requires a non-empty Endpoint.");
            }

            if (!string.IsNullOrWhiteSpace(providerOpt.Endpoint) &&
                (!Uri.TryCreate(providerOpt.Endpoint, UriKind.Absolute, out var endpointUri) ||
                 (endpointUri.Scheme != Uri.UriSchemeHttp && endpointUri.Scheme != Uri.UriSchemeHttps)))
            {
                failures.Add($"Provider '{key}' Endpoint must be an absolute HTTP or HTTPS URI.");
            }
        }
    }
}
