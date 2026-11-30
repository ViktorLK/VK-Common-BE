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
    }

    static partial void ValidateFeatureCustom(VKNegotiationOptions options, System.Collections.Generic.List<string> failures)
    {
        if (options.ComplexSchemaPropertyThreshold < 1)
        {
            failures.Add("ComplexSchemaPropertyThreshold must be at least 1.");
        }

        if (options.MaxCacheEntries < 1)
        {
            failures.Add("MaxCacheEntries must be at least 1.");
        }
    }
}
