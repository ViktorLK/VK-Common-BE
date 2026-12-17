using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.Cognition.Attention.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Feature marker and DI registration hub for Cognition/Attention (opt-in: RegisterByDefault = false).
/// Follows BB.02, BB.06, and BB.08.
/// </summary>
[VKFeature(typeof(CognitionFeature), OptionsType = typeof(VKAttentionOptions), RegisterByDefault = false)]
internal sealed partial class AttentionFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAttentionOptions options)
    {
        services.TryAddScoped<IVKAttentionFilter, DefaultAttentionFilter>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, AttentionPipelineStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKAttentionOptions options, List<string> failures)
    {
        if (options.MaxFocusItems <= 0)
        {
            failures.Add("Attention.MaxFocusItems must be a positive integer.");
        }

        if (options.SaliencyThreshold is < 0.0 or > 1.0)
        {
            failures.Add("Attention.SaliencyThreshold must be between 0.0 and 1.0.");
        }

        if (options.MaxEchoCandidates < 0)
        {
            failures.Add("Attention.MaxEchoCandidates must be non-negative.");
        }

        if (options.DepthPriority is < 0 or > 999)
        {
            failures.Add("Attention.DepthPriority must be between 0 and 999.");
        }
    }
}
