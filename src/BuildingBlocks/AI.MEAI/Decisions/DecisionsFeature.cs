using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI.MEAI.Decisions.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI;

/// <summary>
/// Native Decisions feature marker and registration hub for VK.Blocks.AI.MEAI.
/// </summary>
// [SG Marker]
[VKFeature(typeof(VKAIMEAIBlock), OptionsType = typeof(VKAIMEAIDecisionsOptions))]
internal sealed partial class DecisionsFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAIMEAIDecisionsOptions options)
    {
        _ = options;
        VKAIMEAIBlock.ReplaceContractFallbackOrAdd<IVKDecisionEngine, DefaultDecisionEngine>(services, ServiceLifetime.Scoped);
    }
}
