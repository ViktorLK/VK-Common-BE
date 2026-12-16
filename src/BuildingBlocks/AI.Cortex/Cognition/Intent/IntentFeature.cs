using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.Cognition.Intent.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Feature marker and DI registration hub for Cognition/Intent.
/// Follows BB.02, BB.06, and BB.08.
/// </summary>
[VKFeature(typeof(CognitionFeature), OptionsType = typeof(VKIntentOptions))]
internal sealed partial class IntentFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKIntentOptions options)
    {
        services.TryAddScoped<IVKIntentRouter, DefaultIntentRouter>();
        services.TryAddSingleton<HeuristicIntentRouter>();
        services.TryAddSingleton<IVKIntentArbiter, DefaultIntentArbiter>();
        services.TryAddSingleton<IVKIntentPlan<VKDefaultTurnIntent>>(_ => VKDefaultTurnIntent.Plan);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, IntentPipelineStage<VKDefaultTurnIntent>>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKIntentOptions options, List<string> failures)
    {
        if (options.ExtractionTimeoutMs <= 0)
        {
            failures.Add("Intent.ExtractionTimeoutMs must be a positive integer.");
        }

        if (options.BudgetShare is <= 0.0 or > 1.0)
        {
            failures.Add("Intent.BudgetShare must be in (0.0, 1.0].");
        }

        if (options.MaxHistoryMessages < 0)
        {
            failures.Add("Intent.MaxHistoryMessages must be non-negative.");
        }

        if (options.SharedInputTurns < 0)
        {
            failures.Add("Intent.SharedInputTurns must be non-negative.");
        }

        if (options.MaxInputTokens <= 0)
        {
            failures.Add("Intent.MaxInputTokens must be a positive integer.");
        }

        if (options.ConfidenceThreshold is < 0.0 or > 1.0)
        {
            failures.Add("Intent.ConfidenceThreshold must be between 0.0 and 1.0.");
        }

        if (options.LowConfidenceThreshold is < 0.0 or > 1.0)
        {
            failures.Add("Intent.LowConfidenceThreshold must be between 0.0 and 1.0.");
        }

        if (options.DepthPriority is < 0 or > 999)
        {
            failures.Add("Intent.DepthPriority must be between 0 and 999.");
        }
    }
}
