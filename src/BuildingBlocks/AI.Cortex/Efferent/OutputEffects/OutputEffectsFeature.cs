using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.OutputEffects.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// OutputEffects feature marker and registration hub.
/// </summary>
[VKFeature(typeof(EfferentFeature), OptionsType = typeof(VKOutputEffectsOptions))]
internal sealed partial class OutputEffectsFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKOutputEffectsOptions options)
    {
        _ = options;

        services.TryAddScoped<IVKOutputEffectDispatcher, DefaultOutputEffectDispatcher>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, OutputEffectsPipelineStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKOutputEffectsOptions options, List<string> failures)
    {
        _ = options;
        _ = failures;
    }
}
