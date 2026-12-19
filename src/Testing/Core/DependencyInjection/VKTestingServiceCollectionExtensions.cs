using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.Core;

namespace VK.Blocks.Testing;

/// <summary>
/// Dependency injection test helpers for replacing deterministic infrastructure primitives.
/// </summary>
public static class VKTestingServiceCollectionExtensions
{
    /// <summary>
    /// Replaces any existing <see cref="TimeProvider"/> registration with <paramref name="timeProvider"/>.
    /// </summary>
    public static IServiceCollection ReplaceTimeProvider(this IServiceCollection services, TimeProvider timeProvider)
    {
        VKGuard.NotNull(services);
        VKGuard.NotNull(timeProvider);
        services.RemoveAll<TimeProvider>();
        services.AddSingleton(timeProvider);
        return services;
    }

    /// <summary>
    /// Replaces any existing <see cref="IVKGuidGenerator"/> registration with <paramref name="generator"/>.
    /// </summary>
    public static IServiceCollection ReplaceFakeGuidGenerator(
        this IServiceCollection services,
        VKFakeGuidGenerator generator)
    {
        VKGuard.NotNull(services);
        VKGuard.NotNull(generator);
        services.RemoveAll<IVKGuidGenerator>();
        services.AddSingleton<IVKGuidGenerator>(generator);
        return services;
    }
}
