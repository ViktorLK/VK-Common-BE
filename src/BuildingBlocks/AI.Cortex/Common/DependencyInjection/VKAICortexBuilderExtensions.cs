using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Extension methods for customizing AI.Cortex building block registrations via <see cref="IVKAICortexBuilder"/>.
/// Source-generated feature extensions are merged into this partial class.
/// Adheres to [AP.06] (explicit builder overrides) and [ARCH-05].
/// </summary>
// [AP.06]
public static partial class VKAICortexBuilderExtensions
{
    /// <summary>
    /// Overrides the default <see cref="IVKChatTurnOrchestrator"/> implementation.
    /// </summary>
    public static IVKAICortexBuilder OverrideTurnOrchestrator<TOrchestrator>(this IVKAICortexBuilder builder)
        where TOrchestrator : class, IVKChatTurnOrchestrator
    {
        VKGuard.NotNull(builder);
        builder.WithScoped<VKAICortexBlock, IVKChatTurnOrchestrator, TOrchestrator>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKTurnIdempotencyStore"/> implementation.
    /// </summary>
    public static IVKAICortexBuilder OverrideTurnIdempotencyStore<TStore>(this IVKAICortexBuilder builder)
        where TStore : class, IVKTurnIdempotencyStore
    {
        VKGuard.NotNull(builder);
        builder.WithSingleton<VKAICortexBlock, IVKTurnIdempotencyStore, TStore>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKSessionLifecycleCoordinator"/> implementation.
    /// </summary>
    public static IVKAICortexBuilder OverrideSessionLifecycleCoordinator<TCoordinator>(this IVKAICortexBuilder builder)
        where TCoordinator : class, IVKSessionLifecycleCoordinator
    {
        VKGuard.NotNull(builder);
        builder.WithScoped<VKAICortexBlock, IVKSessionLifecycleCoordinator, TCoordinator>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKCrossStoreErasureCoordinator"/> implementation.
    /// </summary>
    public static IVKAICortexBuilder OverrideCrossStoreErasureCoordinator<TCoordinator>(this IVKAICortexBuilder builder)
        where TCoordinator : class, IVKCrossStoreErasureCoordinator
    {
        VKGuard.NotNull(builder);
        builder.WithScoped<VKAICortexBlock, IVKCrossStoreErasureCoordinator, TCoordinator>();
        return builder;
    }

    /// <summary>
    /// Registers an <see cref="IVKSessionEndedHandler"/> extension implementation.
    /// </summary>
    public static IVKAICortexBuilder WithSessionEndedHandler<THandler>(this IVKAICortexBuilder builder)
        where THandler : class, IVKSessionEndedHandler
    {
        VKGuard.NotNull(builder);
        builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKSessionEndedHandler, THandler>());
        return builder;
    }

    /// <summary>
    /// Registers an <see cref="IVKComplianceErasureHandler"/> store adapter implementation.
    /// </summary>
    public static IVKAICortexBuilder WithComplianceErasureHandler<THandler>(this IVKAICortexBuilder builder)
        where THandler : class, IVKComplianceErasureHandler
    {
        VKGuard.NotNull(builder);
        builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKComplianceErasureHandler, THandler>());
        return builder;
    }
}
