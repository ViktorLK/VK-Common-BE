using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.AfferentText.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// AfferentText feature marker and registration hub.
/// </summary>
[VKFeature(typeof(AfferentFeature), OptionsType = typeof(VKAfferentTextOptions), SectionName = "Text")]
internal sealed partial class AfferentTextFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAfferentTextOptions options)
    {
        _ = options;

        services.TryAddScoped<IVKTextSplitter, DefaultTextSplitter>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, AfferentTextPipelineStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKAfferentTextOptions options, List<string> failures)
    {
        _ = options;
        _ = failures;
    }
}
