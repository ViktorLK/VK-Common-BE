using VK.Blocks.AI.Cortex.EfferentGuardrails.Internal;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// EfferentGuardrails feature marker and registration hub.
/// </summary>
[VKFeature(typeof(EfferentFeature), OptionsType = typeof(VKEfferentGuardrailsOptions), SectionName = "Guardrails")]
internal sealed partial class EfferentGuardrailsFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKEfferentGuardrailsOptions options)
    {
        _ = options;

        services.TryAddScoped<IVKEgressGuardrail, DefaultEgressGuardrail>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, EfferentGuardrailsPipelineStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKEfferentGuardrailsOptions options, List<string> failures)
    {
        _ = options;
        _ = failures;
    }
}
