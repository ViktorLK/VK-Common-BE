using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.AfferentTokenics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// AfferentTokenics feature marker and registration hub.
/// </summary>
[VKFeature(typeof(AfferentFeature), OptionsType = typeof(VKAfferentTokenicsOptions), SectionName = "Tokenics")]
internal sealed partial class AfferentTokenicsFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAfferentTokenicsOptions options)
    {
        _ = options;

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, AfferentTokenicsPipelineStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKAfferentTokenicsOptions options, List<string> failures)
    {
        if (options.MaxInputCharacters <= 0)
        {
            failures.Add($"{nameof(VKAfferentTokenicsOptions.MaxInputCharacters)} must be greater than 0.");
        }

        if (options.MaxInputTokens <= 0)
        {
            failures.Add($"{nameof(VKAfferentTokenicsOptions.MaxInputTokens)} must be greater than 0.");
        }

        if (options.BudgetWarningThreshold is <= 0f or > 1f)
        {
            failures.Add($"{nameof(VKAfferentTokenicsOptions.BudgetWarningThreshold)} must be within (0, 1].");
        }
    }
}
