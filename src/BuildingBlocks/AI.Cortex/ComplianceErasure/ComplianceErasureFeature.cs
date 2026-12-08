using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.ComplianceErasure.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Feature marker and DI registration for Compliance Erasure slice (CTX-07).
/// </summary>
[VKFeature(typeof(VKAICortexBlock), OptionsType = typeof(VKComplianceErasureOptions))]
internal sealed partial class ComplianceErasureFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKComplianceErasureOptions options)
    {
        services.TryAddScoped<IVKCrossStoreErasureCoordinator, DefaultCrossStoreErasureCoordinator>();
    }
}
