using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Eidos.PromptJson.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

[VKFeature(typeof(VKAIEidosBlock), OptionsType = typeof(VKPromptJsonOptions), RegisterByDefault = false)]
internal sealed partial class PromptJsonFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKPromptJsonOptions options)
    {
        services.TryAddKeyedSingleton<IVKExpressionModeProjector, PromptJsonProjector>(VKAIEidosExpressionMode.PromptJson);
    }

    static partial void ValidateFeatureCustom(VKPromptJsonOptions options, List<string> failures)
    {
        if (options.MaxCacheEntries < 1)
        {
            failures.Add("MaxCacheEntries must be at least 1.");
        }
    }
}
