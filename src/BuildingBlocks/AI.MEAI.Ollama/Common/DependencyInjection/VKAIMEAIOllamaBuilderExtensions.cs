using VK.Blocks.AI.MEAI.Ollama.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Ollama;

/// <summary>
/// Extension methods for registering the Ollama provider adapter on <see cref="IVKAIMEAIBuilder"/>.
/// Adheres to AP.02 and AP.06.
/// </summary>
public static class VKAIMEAIOllamaBuilderExtensions
{
    /// <summary>
    /// Registers the Ollama provider adapter for AI.MEAI.
    /// </summary>
    public static IVKAIMEAIBuilder AddOllama(this IVKAIMEAIBuilder builder)
    {
        VKGuard.NotNull(builder);
        builder.Services.AddVKBlockMarker<VKAIMEAIOllamaBlock>();
        return builder.AddProviderAdapter<OllamaProviderAdapter>();
    }
}
