using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Vestige.Capture.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

[VKFeature(typeof(VKAIVestigeBlock), OptionsType = typeof(VKAIQueryOptions))]
internal sealed partial class QueryFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAIQueryOptions options)
    {
        _ = options;
        services.TryAddSingleton<InMemoryAuditStore>();
        services.TryAddSingleton<IVKAIAuditReader>(sp => sp.GetRequiredService<InMemoryAuditStore>());
    }

    static partial void ValidateFeatureCustom(VKAIQueryOptions options, List<string> failures)
    {
        if (options.DefaultPageSize <= 0)
        {
            failures.Add("DefaultPageSize must be greater than zero.");
        }

        if (options.MaxPageSize < options.DefaultPageSize)
        {
            failures.Add("MaxPageSize must be greater than or equal to DefaultPageSize.");
        }
    }
}
