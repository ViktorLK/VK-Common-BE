using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Psyche.Weaving.Internal;
using VK.Blocks.Core;

// // [AP.03] Internal implementation inside Internal/ folder without VK prefix
namespace VK.Blocks.AI.Psyche;

/// <summary>
/// Weaving feature marker and registration hub.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Feature marker and DI registration hub containing no business logic.")]
[VKFeature(typeof(VKAIPsycheBlock), OptionsType = typeof(VKWeavingOptions))]
internal sealed partial class WeavingFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKWeavingOptions options)
    {
        _ = options;

        // Extractors are now handled by their respective modules (Echo, Persona, Knowledge)

        // Register temporal marker strategy (replaceable by host applications / persona layers)
        services.TryAddSingleton<IVKTemporalMarkerStrategy, DefaultTemporalMarkerStrategy>();

        // Register weaving pipeline tasks
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKWeavingPipelineTask, DefaultPromptReplacementTask>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKWeavingPipelineTask, DefaultTemporalMarkerWeavingTask>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKWeavingPipelineTask, DefaultPromptCacheAdvisorTask>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKWeavingPipelineTask, DefaultTapestryWeavingTask>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, DefaultWeavingStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKWeavingOptions options, List<string> failures)
    {
        if (options.MaxContextBudget.HasValue && options.MaxContextBudget.Value <= 0)
        {
            failures.Add("VKWeavingOptions.MaxContextBudget must be greater than 0 if specified.");
        }

        if (options.ResponseReservedTokens < 0)
        {
            failures.Add("VKWeavingOptions.ResponseReservedTokens cannot be negative.");
        }

        if (string.IsNullOrEmpty(options.SegmentSeparator))
        {
            failures.Add("VKWeavingOptions.SegmentSeparator cannot be null or empty.");
        }

        if (options.MaxReplacementLength.HasValue && options.MaxReplacementLength.Value <= 0)
        {
            failures.Add("VKWeavingOptions.MaxReplacementLength must be greater than 0 if specified.");
        }

        if (options.TemporalMarkerGapThreshold < TimeSpan.Zero)
        {
            failures.Add("VKWeavingOptions.TemporalMarkerGapThreshold cannot be negative.");
        }

        if (string.IsNullOrWhiteSpace(options.TemporalMarkerFormat))
        {
            failures.Add("VKWeavingOptions.TemporalMarkerFormat cannot be null or whitespace.");
        }
    }
}
