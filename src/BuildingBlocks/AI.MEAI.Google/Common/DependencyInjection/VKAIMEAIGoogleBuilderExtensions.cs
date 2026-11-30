using VK.Blocks.AI.MEAI.Google.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Google;

/// <summary>
/// Extension methods for registering the Google Gemini provider adapter on <see cref="IVKAIMEAIBuilder"/>.
/// Adheres to AP.02 and AP.06.
/// </summary>
public static class VKAIMEAIGoogleBuilderExtensions
{
    /// <summary>
    /// Registers the Google Gemini provider adapter for AI.MEAI.
    /// </summary>
    public static IVKAIMEAIBuilder AddGoogle(this IVKAIMEAIBuilder builder)
    {
        VKGuard.NotNull(builder);
        builder.Services.AddVKBlockMarker<VKAIMEAIGoogleBlock>();
        return builder.AddProviderAdapter<GoogleProviderAdapter>();
    }
}
