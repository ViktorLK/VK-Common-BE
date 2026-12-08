using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Eidos.Negotiation.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

[VKFeature(typeof(VKAIEidosBlock), OptionsType = typeof(VKNegotiationOptions))]
internal sealed partial class NegotiationFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKNegotiationOptions options)
    {
        services.TryAddSingleton<IVKContractNegotiator, DefaultContractNegotiator>();
        services.TryAddSingleton<IVKProviderCapabilityDetector, DefaultProviderCapabilityDetector>();
        services.TryAddSingleton<IVKContractProjector, DefaultContractProjector>();
        services.TryAddKeyedSingleton<IVKExpressionModeProjector, StructuredOutputProjector>(VKAIEidosExpressionMode.StructuredOutput);
    }

    static partial void ValidateFeatureCustom(VKNegotiationOptions options, List<string> failures)
    {
        if (!Enum.IsDefined(options.DefaultPreferredMode))
        {
            failures.Add("DefaultPreferredMode must be a defined VKAIEidosExpressionMode value.");
        }

        if (options.MaxCacheEntries < 1)
        {
            failures.Add("MaxCacheEntries must be at least 1.");
        }
    }
}
