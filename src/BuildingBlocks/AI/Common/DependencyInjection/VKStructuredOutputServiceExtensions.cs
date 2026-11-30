using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.StructuredOutput.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Deterministic DI registration and override extensions for <see cref="IVKStructuredOutputProcessor"/>.
/// Follows [ARCH-05], [AP.02], and [AP.06].
/// </summary>
public static class VKStructuredOutputServiceExtensions
{
    /// <summary>
    /// Registers <typeparamref name="TImplementation"/> as the <see cref="IVKStructuredOutputProcessor"/> provider,
    /// replacing only the built-in <see cref="NoOpStructuredOutputProcessor"/> fallback while preserving any explicit host override.
    /// </summary>
    public static IServiceCollection TryReplaceFallbackStructuredOutputProcessor<TImplementation>(this IServiceCollection services)
        where TImplementation : class, IVKStructuredOutputProcessor
    {
        VKGuard.NotNull(services);

        var existing = services.FirstOrDefault(s => s.ServiceType == typeof(IVKStructuredOutputProcessor));
        if (existing is null)
        {
            services.AddSingleton<IVKStructuredOutputProcessor, TImplementation>();
            return services;
        }

        if (existing.ImplementationType == typeof(NoOpStructuredOutputProcessor))
        {
            services.Replace(ServiceDescriptor.Singleton<IVKStructuredOutputProcessor, TImplementation>());
        }

        return services;
    }

    /// <summary>
    /// Explicitly overrides the <see cref="IVKStructuredOutputProcessor"/> implementation on <see cref="IVKAIBuilder"/>.
    /// </summary>
    public static IVKAIBuilder OverrideStructuredOutputProcessor<TImplementation>(this IVKAIBuilder builder)
        where TImplementation : class, IVKStructuredOutputProcessor
    {
        VKGuard.NotNull(builder);
        builder.Services.Replace(ServiceDescriptor.Singleton<IVKStructuredOutputProcessor, TImplementation>());
        return builder;
    }
}
