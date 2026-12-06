using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Eidos.Streaming.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

[VKFeature(typeof(VKAIEidosBlock), OptionsType = typeof(VKStreamingOptions))]
internal sealed partial class StreamingFeature // [AP.01]
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKStreamingOptions options)
    {
        services.TryAddSingleton<IVKStreamingParser, DefaultStreamingParser>();
    }

    static partial void ValidateFeatureCustom(VKStreamingOptions options, List<string> failures)
    {
        if (options.MaxBufferLength < 1024)
        {
            failures.Add("MaxBufferLength must be at least 1024.");
        }
    }
}
