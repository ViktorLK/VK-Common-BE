using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Synapse.Resilience.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse;

[VKFeature(typeof(VKAISynapseBlock), OptionsType = typeof(VKAIResilienceOptions))]
internal sealed partial class AIResilienceFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAIResilienceOptions options)
    {
        _ = options;
        // [AP.02] Idempotent registration
        services.TryAddSingleton<IVKAIFailurePolicy, DefaultAIFailurePolicy>();
    }

    static partial void ValidateFeatureCustom(VKAIResilienceOptions options, List<string> failures)
    {
        if (options.ProviderCooldown <= TimeSpan.Zero)
        {
            failures.Add("ProviderCooldown must be greater than TimeSpan.Zero.");
        }

        if (options.CircuitBreakerFailureThreshold <= 0)
        {
            failures.Add("CircuitBreakerFailureThreshold must be greater than zero.");
        }

        if (options.SlowCallMinimumThroughput <= 0)
        {
            failures.Add("SlowCallMinimumThroughput must be greater than zero.");
        }

        if (options.SlowTtftThreshold is { } slowThreshold && slowThreshold <= TimeSpan.Zero)
        {
            failures.Add("SlowTtftThreshold must be greater than TimeSpan.Zero when specified.");
        }
    }
}
