using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Guardrails.Privacy.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Privacy Guard feature marker and registration hub.
/// </summary>
[VKFeature(typeof(GuardrailsFeature), OptionsType = typeof(VKPrivacyOptions))]
internal sealed partial class PrivacyFeature
{
    /// <summary>Add privacy services here</summary>
    // [SG Hook]
    static partial void RegisterFeatureCustom(IServiceCollection services, VKPrivacyOptions options)
    {
        _ = options;
        var existing = services.FirstOrDefault(d => d.ServiceType == typeof(IVKPrivacyFilter));
        if (existing?.ImplementationType == typeof(NoOpPrivacyFilter))
        {
            services.Replace(ServiceDescriptor.Singleton<IVKPrivacyFilter, DefaultPrivacyFilter>());
        }
        else
        {
            services.TryAddSingleton<IVKPrivacyFilter, DefaultPrivacyFilter>();
        }
    }
}
