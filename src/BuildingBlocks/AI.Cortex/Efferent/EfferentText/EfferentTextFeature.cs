using VK.Blocks.AI.Cortex.EfferentText.Internal;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// EfferentText feature marker and registration hub.
/// </summary>
[VKFeature(typeof(EfferentFeature), OptionsType = typeof(VKEfferentTextOptions), SectionName = "Text")]
internal sealed partial class EfferentTextFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKEfferentTextOptions options)
    {
        _ = options;

        services.TryAddScoped<IVKEfferentTextFormatter, DefaultEfferentTextFormatter>();
        services.TryAddScoped<IVKEgressPacer, DefaultEgressPacer>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, EfferentTextPipelineStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKEfferentTextOptions options, List<string> failures)
    {
        if (options.BaseCharDelayMs < 0)
        {
            failures.Add($"{nameof(VKEfferentTextOptions.BaseCharDelayMs)} must be non-negative.");
        }

        if (options.SentenceEndDelayMs < 0)
        {
            failures.Add($"{nameof(VKEfferentTextOptions.SentenceEndDelayMs)} must be non-negative.");
        }

        if (options.ClauseEndDelayMs < 0)
        {
            failures.Add($"{nameof(VKEfferentTextOptions.ClauseEndDelayMs)} must be non-negative.");
        }

        if (options.ParagraphEndDelayMs < 0)
        {
            failures.Add($"{nameof(VKEfferentTextOptions.ParagraphEndDelayMs)} must be non-negative.");
        }

        if (options.InitialThinkingDelayMs < 0)
        {
            failures.Add($"{nameof(VKEfferentTextOptions.InitialThinkingDelayMs)} must be non-negative.");
        }

        if (options.JitterFactor is < 0.0 or > 1.0)
        {
            failures.Add($"{nameof(VKEfferentTextOptions.JitterFactor)} must be within [0, 1].");
        }
    }
}
