using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Decisions.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Service registration helpers for replacing or overriding <see cref="IVKDecisionEngine"/>.
/// </summary>
public static class VKDecisionServiceExtensions
{
    /// <summary>
    /// Replaces the default <see cref="NoOpDecisionEngine"/> fallback with a provided <typeparamref name="TImplementation"/>,
    /// without overriding an explicit user-supplied implementation.
    /// </summary>
    /// <typeparam name="TImplementation">The provided decision engine implementation.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="lifetime">The service lifetime.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection TryReplaceFallbackDecisionEngine<TImplementation>(
        this IServiceCollection services,
        ServiceLifetime lifetime = ServiceLifetime.Singleton)
        where TImplementation : class, IVKDecisionEngine
    {
        VKGuard.NotNull(services);

        var existing = services.FirstOrDefault(static descriptor =>
            descriptor.ServiceType == typeof(IVKDecisionEngine) && !descriptor.IsKeyedService);

        if (existing is null)
        {
            services.Add(ServiceDescriptor.Describe(typeof(IVKDecisionEngine), typeof(TImplementation), lifetime));
            return services;
        }

        if (existing.ImplementationType == typeof(NoOpDecisionEngine))
        {
            services.Remove(existing);
            services.Add(ServiceDescriptor.Describe(typeof(IVKDecisionEngine), typeof(TImplementation), lifetime));
        }

        return services;
    }

    /// <summary>
    /// Explicitly overrides any registered <see cref="IVKDecisionEngine"/> with <typeparamref name="TImplementation"/>.
    /// </summary>
    /// <typeparam name="TImplementation">The custom decision engine implementation.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="lifetime">The service lifetime.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection OverrideDecisionEngine<TImplementation>(
        this IServiceCollection services,
        ServiceLifetime lifetime = ServiceLifetime.Singleton)
        where TImplementation : class, IVKDecisionEngine
    {
        VKGuard.NotNull(services);
        services.Replace(ServiceDescriptor.Describe(typeof(IVKDecisionEngine), typeof(TImplementation), lifetime));
        return services;
    }
}
