using System.Linq;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.MEAI.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI;

/// <summary>
/// Extension methods for customizing AI.Extensions building block registrations via <see cref="IVKAIMEAIBuilder"/>.
/// Adheres to AP.06 (Anti-overprotection: explicit builder overrides).
/// </summary>
public static partial class VKAIMEAIBuilderExtensions
{
    /// <summary>
    /// Overrides the default <see cref="IVKChatEngine"/> implementation.
    /// </summary>
    public static IVKAIMEAIBuilder OverrideChatEngine<TEngine>(this IVKAIMEAIBuilder builder)
        where TEngine : class, IVKChatEngine
    {
        VKGuard.NotNull(builder);
        builder.WithScoped<VKAIMEAIBlock, IVKChatEngine, TEngine>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKTextEngine"/> implementation.
    /// </summary>
    public static IVKAIMEAIBuilder OverrideTextEngine<TEngine>(this IVKAIMEAIBuilder builder)
        where TEngine : class, IVKTextEngine
    {
        VKGuard.NotNull(builder);
        builder.WithScoped<VKAIMEAIBlock, IVKTextEngine, TEngine>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKSpeechEngine"/> implementation.
    /// </summary>
    public static IVKAIMEAIBuilder OverrideSpeechEngine<TEngine>(this IVKAIMEAIBuilder builder)
        where TEngine : class, IVKSpeechEngine
    {
        VKGuard.NotNull(builder);
        builder.WithScoped<VKAIMEAIBlock, IVKSpeechEngine, TEngine>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKTranscriptionEngine"/> implementation.
    /// </summary>
    public static IVKAIMEAIBuilder OverrideTranscriptionEngine<TEngine>(this IVKAIMEAIBuilder builder)
        where TEngine : class, IVKTranscriptionEngine
    {
        VKGuard.NotNull(builder);
        builder.WithScoped<VKAIMEAIBlock, IVKTranscriptionEngine, TEngine>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKImageGenerationEngine"/> implementation.
    /// </summary>
    public static IVKAIMEAIBuilder OverrideImageGenerationEngine<TEngine>(this IVKAIMEAIBuilder builder)
        where TEngine : class, IVKImageGenerationEngine
    {
        VKGuard.NotNull(builder);
        builder.WithScoped<VKAIMEAIBlock, IVKImageGenerationEngine, TEngine>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKEmbeddingsEngine"/> implementation.
    /// </summary>
    public static IVKAIMEAIBuilder OverrideEmbeddingsEngine<TEngine>(this IVKAIMEAIBuilder builder)
        where TEngine : class, IVKEmbeddingsEngine
    {
        VKGuard.NotNull(builder);
        builder.WithScoped<VKAIMEAIBlock, IVKEmbeddingsEngine, TEngine>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKPrivacyFilter"/> implementation.
    /// </summary>
    public static IVKAIMEAIBuilder OverridePrivacyFilter<TFilter>(this IVKAIMEAIBuilder builder)
        where TFilter : class, IVKPrivacyFilter
    {
        VKGuard.NotNull(builder);
        builder.WithSingleton<VKAIMEAIBlock, IVKPrivacyFilter, TFilter>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKInjectionDetector"/> implementation.
    /// </summary>
    public static IVKAIMEAIBuilder OverrideInjectionDetector<TDetector>(this IVKAIMEAIBuilder builder)
        where TDetector : class, IVKInjectionDetector
    {
        VKGuard.NotNull(builder);
        builder.WithSingleton<VKAIMEAIBlock, IVKInjectionDetector, TDetector>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKTokenCounter"/> implementation.
    /// </summary>
    public static IVKAIMEAIBuilder OverrideTokenCounter<TCounter>(this IVKAIMEAIBuilder builder)
        where TCounter : class, IVKTokenCounter
    {
        VKGuard.NotNull(builder);
        builder.WithSingleton<VKAIMEAIBlock, IVKTokenCounter, TCounter>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKAICache"/> implementation.
    /// </summary>
    public static IVKAIMEAIBuilder OverrideAICache<TCache>(this IVKAIMEAIBuilder builder)
        where TCache : class, IVKAICache
    {
        VKGuard.NotNull(builder);
        builder.WithSingleton<VKAIMEAIBlock, IVKAICache, TCache>();
        return builder;
    }

    /// <summary>
    /// Overrides the singleton <see cref="IChatClient"/> registration (and keyed lookups).
    /// </summary>
    public static IVKAIMEAIBuilder OverrideChatClient<TClient>(this IVKAIMEAIBuilder builder)
        where TClient : class, IChatClient
    {
        VKGuard.NotNull(builder);
        builder.WithSingleton<VKAIMEAIBlock, IChatClient, TClient>();
        builder.Services.Replace(ServiceDescriptor.KeyedSingleton<IChatClient>(
            KeyedService.AnyKey,
            static (sp, _) => sp.GetRequiredService<IChatClient>()));
        return builder;
    }

    /// <summary>
    /// Overrides the singleton <see cref="IEmbeddingGenerator{String, Embedding}"/> registration (and keyed lookups).
    /// </summary>
    public static IVKAIMEAIBuilder OverrideEmbeddingGenerator<TGenerator>(this IVKAIMEAIBuilder builder)
        where TGenerator : class, IEmbeddingGenerator<string, Embedding<float>>
    {
        VKGuard.NotNull(builder);
        builder.WithSingleton<VKAIMEAIBlock, IEmbeddingGenerator<string, Embedding<float>>, TGenerator>();
        builder.Services.Replace(ServiceDescriptor.KeyedSingleton<IEmbeddingGenerator<string, Embedding<float>>>(
            KeyedService.AnyKey,
            static (sp, _) => sp.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>()));
        return builder;
    }

    /// <summary>
    /// Registers a provider adapter implementation for AI.MEAI.
    /// </summary>
    public static IVKAIMEAIBuilder AddProviderAdapter<TAdapter>(this IVKAIMEAIBuilder builder)
        where TAdapter : class, IVKMEAIProviderAdapter
    {
        VKGuard.NotNull(builder);
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IVKMEAIProviderAdapter, TAdapter>());
        return builder;
    }

    /// <summary>
    /// Registers a provider adapter instance for AI.MEAI if an adapter for its <see cref="IVKMEAIProviderAdapter.Provider"/> is not already registered.
    /// </summary>
    public static IVKAIMEAIBuilder AddProviderAdapter(this IVKAIMEAIBuilder builder, IVKMEAIProviderAdapter adapter)
    {
        VKGuard.NotNull(builder);
        VKGuard.NotNull(adapter);
        var adapterType = adapter.GetType();
        var alreadyRegistered = Enumerable.Any(
            builder.Services,
            d => d.ServiceType == typeof(IVKMEAIProviderAdapter) &&
                 ((d.ImplementationInstance is IVKMEAIProviderAdapter existing && existing.Provider == adapter.Provider) ||
                  d.ImplementationType == adapterType));
        if (!alreadyRegistered)
        {
            builder.Services.Add(ServiceDescriptor.Singleton<IVKMEAIProviderAdapter>(adapter));
        }

        return builder;
    }
}
