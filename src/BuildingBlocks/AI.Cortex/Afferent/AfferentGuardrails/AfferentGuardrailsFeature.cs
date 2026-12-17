using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.AfferentGuardrails.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// AfferentGuardrails feature marker and registration hub.
/// </summary>
[VKFeature(typeof(AfferentFeature), OptionsType = typeof(VKAfferentGuardrailsOptions), SectionName = "Guardrails")]
internal sealed partial class AfferentGuardrailsFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAfferentGuardrailsOptions options)
    {
        _ = options;

        services.TryAddScoped<IVKIngressGuardrail, DefaultIngressGuardrail>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, AfferentGuardrailsPipelineStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKAfferentGuardrailsOptions options, List<string> failures)
    {
        _ = options;
        _ = failures;
    }
}
