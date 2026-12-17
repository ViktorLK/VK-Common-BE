using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Afferent parent feature marker and registration hub for single-turn ingress and ambient perception slices.
/// Follows BB.06 and BB.08.
/// </summary>
[VKFeature(typeof(VKAICortexBlock), OptionsType = typeof(VKAfferentOptions))]
internal sealed partial class AfferentFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAfferentOptions options)
    {
        _ = services;
        _ = options;
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKAfferentOptions options, List<string> failures)
    {
        _ = options;
        _ = failures;
    }
}
