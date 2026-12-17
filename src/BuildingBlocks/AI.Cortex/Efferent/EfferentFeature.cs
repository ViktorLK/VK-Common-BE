using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Efferent parent feature marker and registration hub for single-turn egress and output effect slices.
/// Follows BB.06 and BB.08.
/// </summary>
[VKFeature(typeof(VKAICortexBlock), OptionsType = typeof(VKEfferentOptions))]
internal sealed partial class EfferentFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKEfferentOptions options)
    {
        _ = services;
        _ = options;
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKEfferentOptions options, List<string> failures)
    {
        _ = options;
        _ = failures;
    }
}
