using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.EfferentAudio.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// EfferentAudio feature marker and registration hub.
/// </summary>
[VKFeature(typeof(EfferentFeature), OptionsType = typeof(VKEfferentAudioOptions), SectionName = "Audio", RegisterByDefault = false)]
internal sealed partial class EfferentAudioFeature
{
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKEfferentAudioOptions options)
    {
        _ = options;

        services.TryAddSingleton<IVKSpeechTextNormalizer, DefaultSpeechTextNormalizer>();
        services.TryAddScoped<IVKEfferentAudioService, DefaultEfferentAudioService>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, EfferentAudioPipelineStage>());
    }

    // [SG Hook]
    static partial void ValidateFeatureCustom(VKEfferentAudioOptions options, List<string> failures)
    {
        if (string.IsNullOrWhiteSpace(options.DefaultVoice))
        {
            failures.Add($"{nameof(VKEfferentAudioOptions.DefaultVoice)} cannot be empty.");
        }

        if (options.Speed is <= 0f or > 4.0f)
        {
            failures.Add($"{nameof(VKEfferentAudioOptions.Speed)} must be within (0, 4].");
        }

        if (string.IsNullOrWhiteSpace(options.AudioFormat))
        {
            failures.Add($"{nameof(VKEfferentAudioOptions.AudioFormat)} cannot be empty.");
        }

        if (options.MaxTextLength <= 0)
        {
            failures.Add($"{nameof(VKEfferentAudioOptions.MaxTextLength)} must be greater than zero.");
        }

        if (options.StreamingMinFirstSentenceChars <= 0)
        {
            failures.Add($"{nameof(VKEfferentAudioOptions.StreamingMinFirstSentenceChars)} must be greater than zero.");
        }

        if (options.StreamingMaxBufferChars < options.StreamingMinFirstSentenceChars)
        {
            failures.Add($"{nameof(VKEfferentAudioOptions.StreamingMaxBufferChars)} must be >= {nameof(VKEfferentAudioOptions.StreamingMinFirstSentenceChars)}.");
        }
    }
}
