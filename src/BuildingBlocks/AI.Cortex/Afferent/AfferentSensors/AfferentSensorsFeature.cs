using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.AfferentSensors.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// AfferentSensors feature marker and registration hub.
/// </summary>
[VKFeature(typeof(AfferentFeature), OptionsType = typeof(VKAfferentSensorsOptions), SectionName = "Sensors", RegisterByDefault = false)]
internal sealed partial class AfferentSensorsFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAfferentSensorsOptions options)
    {
        _ = options;

        services.TryAddSingleton<IVKSystemEventDispatcher, DefaultSystemEventDispatcher>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, AfferentSensorsPipelineStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKAfferentSensorsOptions options, List<string> failures)
    {
        _ = options;
        _ = failures;
    }
}
