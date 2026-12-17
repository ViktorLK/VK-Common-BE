using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Cognition parent feature marker and registration hub.
/// Follows BB.06 and BB.08.
/// </summary>
[VKFeature(typeof(VKAICortexBlock), OptionsType = typeof(VKCognitionOptions))]
internal sealed partial class CognitionFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKCognitionOptions options)
    {
        _ = services;
        _ = options;
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKCognitionOptions options, List<string> failures)
    {
        _ = options;
        _ = failures;
    }
}
