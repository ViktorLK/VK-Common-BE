using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Tokenics.Counting.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Token Counting feature marker and registration hub.
/// </summary>
// [SG Marker]
[VKFeature(typeof(TokenicsFeature), OptionsType = typeof(VKCountingOptions))]
internal sealed partial class CountingFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKCountingOptions options)
    {
        _ = options;
        services.TryAddSingleton<DefaultTokenCounter>();
        services.TryAddSingleton<IVKTokenCounter>(static sp => sp.GetRequiredService<DefaultTokenCounter>());
        services.TryAddSingleton<IVKTokenizer>(static sp => sp.GetRequiredService<DefaultTokenCounter>());
    }

    /// <summary>Add counting-specific validation logic here</summary>
    // [SG Hook]
    static partial void ValidateFeatureCustom(VKCountingOptions options, System.Collections.Generic.List<string> failures)
    {
        if (options.EstimationMultiplier <= 0f || !float.IsFinite(options.EstimationMultiplier))
        {
            failures.Add($"{nameof(VKCountingOptions.EstimationMultiplier)} must be a finite positive number.");
        }
    }
}
