using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace VK.Blocks.AI.Synapse.Common.DependencyInjection.Internal;

/// <summary>
/// Registration helpers preserving host-registered implementations over <see cref="VKAIBlock"/> NoOp defaults.
/// </summary>
internal static class SynapseServiceCollectionExtensions
{
    public static void ReplaceContractFallbackOrAdd<TInterface, TImplementation>(
        this IServiceCollection services,
        ServiceLifetime lifetime)
        where TInterface : class
        where TImplementation : class, TInterface
    {
        var descriptor = services.FirstOrDefault(static s => s.ServiceType == typeof(TInterface));
        if (descriptor is null)
        {
            services.Add(ServiceDescriptor.Describe(typeof(TInterface), typeof(TImplementation), lifetime));
            return;
        }

        // [ARCH-05] [AP.06] Replace only Fallback-tier defaults owned by VK.Blocks.AI;
        // preserve any host-registered custom implementation regardless of registration order.
        if (descriptor.ImplementationType?.Assembly == typeof(VKAIBlock).Assembly)
        {
            services.Replace(ServiceDescriptor.Describe(typeof(TInterface), typeof(TImplementation), lifetime));
        }
    }
}
