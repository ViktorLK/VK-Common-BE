using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.Cognition.Appraisal.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Feature marker and DI registration hub for Cognition/Appraisal (opt-in: RegisterByDefault = false).
/// Follows BB.02, BB.06, and BB.08.
/// </summary>
[VKFeature(typeof(CognitionFeature), OptionsType = typeof(VKAppraisalOptions), RegisterByDefault = false)]
internal sealed partial class AppraisalFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAppraisalOptions options)
    {
        services.TryAddScoped<IVKAppraisalEngine, DefaultAppraisalEngine>();
        services.TryAddSingleton<NoOpAppraisalEngine>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, AppraisalPipelineStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKAppraisalOptions options, List<string> failures)
    {
        if (options.TimeoutMs <= 0)
        {
            failures.Add("Appraisal.TimeoutMs must be a positive integer.");
        }

        if (options.MaxHistoryMessages < 0)
        {
            failures.Add("Appraisal.MaxHistoryMessages must be non-negative.");
        }

        if (options.DepthPriority is < 0 or > 999)
        {
            failures.Add("Appraisal.DepthPriority must be between 0 and 999.");
        }
    }
}
