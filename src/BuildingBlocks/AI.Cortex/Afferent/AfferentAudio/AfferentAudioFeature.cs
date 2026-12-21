using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.AfferentAudio.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// AfferentAudio feature marker and registration hub.
/// </summary>
[VKFeature(typeof(AfferentFeature), OptionsType = typeof(VKAfferentAudioOptions), SectionName = "Audio", RegisterByDefault = false)]
internal sealed partial class AfferentAudioFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAfferentAudioOptions options)
    {
        _ = options;

        services.TryAddScoped<IVKAfferentAudioService, DefaultAfferentAudioService>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, AfferentAudioPipelineStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKAfferentAudioOptions options, List<string> failures)
    {
        if (options.MaxAudioDurationSeconds <= 0)
        {
            failures.Add($"{nameof(VKAfferentAudioOptions.MaxAudioDurationSeconds)} must be greater than zero.");
        }

        if (options.MaxAudioBytes <= 0)
        {
            failures.Add($"{nameof(VKAfferentAudioOptions.MaxAudioBytes)} must be greater than zero.");
        }
    }
}
