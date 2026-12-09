using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Synapse.Common.DependencyInjection.Internal;
using VK.Blocks.AI.Synapse.Routing.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse;

[VKFeature(typeof(VKAISynapseBlock), OptionsType = typeof(VKRoutingOptions))]
internal sealed partial class RoutingFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKRoutingOptions options)
    {
        // [AP.02] Always register observer so post-call cost/usage observation remains active in cost-only gateway mode.
        services.TryAddSingleton<InFlightAttemptRegistry>();
        services.ReplaceContractFallbackOrAdd<IVKAIInvocationObserver, DefaultAIInvocationObserver>(ServiceLifetime.Singleton);

        if (options.Enabled)
        {
            services.TryAddSingleton<IVKAIConnectionStore, InMemoryAIConnectionStore>();
            services.TryAddSingleton<IVKAIRouter, DefaultAIRouter>();
            services.TryAddSingleton<IVKAIProviderPool, DefaultAIProviderPool>();
            services.TryAddSingleton<IVKAIAffinityPinStore, InMemoryAffinityPinStore>();

            // Override VK.Blocks.AI NoOp default when routing is enabled [AP.02] [AP.06]
            services.ReplaceContractFallbackOrAdd<IVKAIRoutingPolicy, DefaultAIRoutingPolicy>(ServiceLifetime.Singleton);
        }
    }

    static partial void ValidateFeatureCustom(VKRoutingOptions options, List<string> failures)
    {
        if (!options.Enabled)
        {
            return;
        }

        if (options.MaxFallbackAttempts <= 0)
        {
            failures.Add("MaxFallbackAttempts must be greater than zero.");
        }

        if (options.Profiles is null || options.Profiles.Count == 0)
        {
            failures.Add("At least one routing profile must be configured when routing is enabled (set Enabled = false for cost-only gateway mode).");
            return;
        }

        var profileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in options.Profiles)
        {
            if (string.IsNullOrWhiteSpace(profile.Name))
            {
                failures.Add("Each routing profile must specify a non-empty Name.");
            }
            else
            {
                profileNames.Add(profile.Name);
            }

            if (profile.CandidateConnectionIds is null || profile.CandidateConnectionIds.Count == 0)
            {
                failures.Add($"Profile '{profile.Name}' must have at least one candidate connection ID.");
            }
        }

        foreach (var profile in options.Profiles)
        {
            if (!string.IsNullOrWhiteSpace(profile.FallbackProfileName))
            {
                if (string.Equals(profile.FallbackProfileName, profile.Name, StringComparison.OrdinalIgnoreCase))
                {
                    failures.Add($"Profile '{profile.Name}' cannot reference itself as FallbackProfileName.");
                }
                else if (!profileNames.Contains(profile.FallbackProfileName))
                {
                    failures.Add($"Profile '{profile.Name}' references unknown FallbackProfileName '{profile.FallbackProfileName}'.");
                }
            }
        }
    }
}
