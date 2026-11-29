using VK.Blocks.AI.MEAI.OpenAI.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.OpenAI;

/// <summary>
/// Extension methods for registering OpenAI, Azure OpenAI, and OpenAI-compatible provider adapters on <see cref="IVKAIMEAIBuilder"/>.
/// Adheres to AP.02 and AP.06.
/// </summary>
public static class VKAIMEAIOpenAIBuilderExtensions
{
    /// <summary>
    /// Registers the OpenAI provider adapter for AI.MEAI.
    /// </summary>
    public static IVKAIMEAIBuilder AddOpenAI(this IVKAIMEAIBuilder builder)
    {
        VKGuard.NotNull(builder);
        builder.Services.AddVKBlockMarker<VKAIMEAIOpenAIBlock>();
        return builder.AddProviderAdapter<OpenAIProviderAdapter>();
    }

    /// <summary>
    /// Registers the Azure OpenAI provider adapter for AI.MEAI.
    /// </summary>
    public static IVKAIMEAIBuilder AddAzureOpenAI(this IVKAIMEAIBuilder builder)
    {
        VKGuard.NotNull(builder);
        builder.Services.AddVKBlockMarker<VKAIMEAIOpenAIBlock>();
        return builder.AddProviderAdapter<AzureOpenAIProviderAdapter>();
    }

    /// <summary>
    /// Registers an OpenAI-compatible provider adapter (e.g. Custom, DeepSeek, XAI, Mistral) for AI.MEAI.
    /// </summary>
    public static IVKAIMEAIBuilder AddOpenAICompatible(
        this IVKAIMEAIBuilder builder,
        VKAIProviderType provider = VKAIProviderType.Custom)
    {
        VKGuard.NotNull(builder);
        builder.Services.AddVKBlockMarker<VKAIMEAIOpenAIBlock>();
        return builder.AddProviderAdapter(new OpenAICompatibleProviderAdapter(provider));
    }
}
