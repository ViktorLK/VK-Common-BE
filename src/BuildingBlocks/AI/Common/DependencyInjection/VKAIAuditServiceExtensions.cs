using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Audit.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Deterministic DI registration and override extensions for <see cref="IVKAIAuditSink"/> ([ARCH-05], [AP.06]).
/// </summary>
public static class VKAIAuditServiceExtensions
{
    /// <summary>
    /// Registers <typeparamref name="TImplementation"/> as the <see cref="IVKAIAuditSink"/> provider,
    /// replacing only the built-in <see cref="NoOpAIAuditSink"/> fallback while preserving any explicit host override.
    /// </summary>
    public static IServiceCollection TryReplaceFallbackAIAuditSink<TImplementation>(this IServiceCollection services)
        where TImplementation : class, IVKAIAuditSink
    {
        VKGuard.NotNull(services);

        var existing = services.FirstOrDefault(s => s.ServiceType == typeof(IVKAIAuditSink));
        if (existing is null)
        {
            services.AddSingleton<IVKAIAuditSink, TImplementation>();
            return services;
        }

        if (existing.ImplementationType == typeof(NoOpAIAuditSink))
        {
            services.Replace(ServiceDescriptor.Singleton<IVKAIAuditSink, TImplementation>());
        }

        return services;
    }

    /// <summary>
    /// Explicitly overrides the <see cref="IVKAIAuditSink"/> implementation on <see cref="IVKAIBuilder"/>.
    /// </summary>
    public static IVKAIBuilder OverrideAIAuditSink<TImplementation>(this IVKAIBuilder builder)
        where TImplementation : class, IVKAIAuditSink
    {
        VKGuard.NotNull(builder);
        builder.Services.Replace(ServiceDescriptor.Singleton<IVKAIAuditSink, TImplementation>());
        return builder;
    }
}
