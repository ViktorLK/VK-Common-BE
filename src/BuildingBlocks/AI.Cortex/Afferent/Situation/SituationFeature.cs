using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.Situation.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Feature marker and registration hub for the Situational Presence grounding feature.
/// Following BB.02, BB.03, and BB.06.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Feature marker and DI registration hub containing no business logic.")]
[VKFeature(typeof(AfferentFeature), OptionsType = typeof(VKSituationOptions), RegisterByDefault = false)]
internal sealed partial class SituationFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKSituationOptions options) // [SG Hook]
    {
        _ = options;

        services.TryAddScoped<IVKSituationRepository, InMemorySituationRepository>();
        services.TryAddSingleton<IVKSituationRenderer, DefaultSituationRenderer>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, DefaultSituationStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKSituationOptions options, List<string> failures)
    {
        _ = options;
        _ = failures;
    }
}
