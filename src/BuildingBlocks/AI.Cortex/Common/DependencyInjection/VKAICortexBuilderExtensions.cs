using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.Cognition.Appraisal.Internal;
using VK.Blocks.AI.Cortex.Cognition.Intent.Internal;
using VK.Blocks.AI.Psyche;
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

    /// <summary>
    /// Overrides the default <see cref="IVKCortexCorrelationAccessor"/> implementation.
    /// </summary>
    public static IVKAICortexBuilder OverrideCorrelationAccessor<TAccessor>(this IVKAICortexBuilder builder)
        where TAccessor : class, IVKCortexCorrelationAccessor
    {
        VKGuard.NotNull(builder);
        builder.WithSingleton<VKAICortexBlock, IVKCortexCorrelationAccessor, TAccessor>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKIntentRouter"/> implementation.
    /// </summary>
    public static IVKAICortexBuilder OverrideIntentRouter<TRouter>(this IVKAICortexBuilder builder)
        where TRouter : class, IVKIntentRouter
    {
        VKGuard.NotNull(builder);
        builder.WithScoped<VKAICortexBlock, IVKIntentRouter, TRouter>();
        return builder;
    }

    /// <summary>
    /// Configures the Intent slice to use the deterministic zero-LLM heuristic router.
    /// </summary>
    public static IVKAICortexBuilder UseHeuristicIntentRouter(this IVKAICortexBuilder builder)
    {
        VKGuard.NotNull(builder);
        builder.WithSingleton<VKAICortexBlock, IVKIntentRouter, HeuristicIntentRouter>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKIntentArbiter"/> implementation.
    /// </summary>
    public static IVKAICortexBuilder OverrideIntentArbiter<TArbiter>(this IVKAICortexBuilder builder)
        where TArbiter : class, IVKIntentArbiter
    {
        VKGuard.NotNull(builder);
        builder.WithSingleton<VKAICortexBlock, IVKIntentArbiter, TArbiter>();
        return builder;
    }

    /// <summary>
    /// Registers or overrides the <see cref="IVKSemanticTextMatcher"/> used by heuristic intent routing.
    /// </summary>
    public static IVKAICortexBuilder OverrideSemanticTextMatcher<TMatcher>(this IVKAICortexBuilder builder)
        where TMatcher : class, IVKSemanticTextMatcher
    {
        VKGuard.NotNull(builder);
        builder.WithSingleton<VKAICortexBlock, IVKSemanticTextMatcher, TMatcher>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKAttentionFilter"/> implementation.
    /// </summary>
    public static IVKAICortexBuilder OverrideAttentionFilter<TFilter>(this IVKAICortexBuilder builder)
        where TFilter : class, IVKAttentionFilter
    {
        VKGuard.NotNull(builder);
        builder.WithScoped<VKAICortexBlock, IVKAttentionFilter, TFilter>();
        return builder;
    }

    /// <summary>
    /// Overrides the default <see cref="IVKAppraisalEngine"/> implementation.
    /// </summary>
    public static IVKAICortexBuilder OverrideAppraisalEngine<TEngine>(this IVKAICortexBuilder builder)
        where TEngine : class, IVKAppraisalEngine
    {
        VKGuard.NotNull(builder);
        builder.WithScoped<VKAICortexBlock, IVKAppraisalEngine, TEngine>();
        return builder;
    }

    /// <summary>
    /// Configures the Appraisal slice to use the neutral no-op engine without external LLM calls.
    /// </summary>
    public static IVKAICortexBuilder UseNoOpAppraisalEngine(this IVKAICortexBuilder builder)
    {
        VKGuard.NotNull(builder);
        builder.WithSingleton<VKAICortexBlock, IVKAppraisalEngine, NoOpAppraisalEngine>();
        return builder;
    }

    /// <summary>
    /// Registers the Intent slice with a custom declarative <see cref="IVKIntentContract{TSelf}"/> contract
    /// and replaces the default <see cref="VKDefaultTurnIntent"/> pipeline stage ([ADR-027]).
    /// </summary>
    public static IVKAICortexBuilder AddVKIntent<TIntent>(
        this IVKAICortexBuilder builder,
        Func<VKIntentOptions, VKIntentOptions>? transform = null)
        where TIntent : class, IVKIntentContract<TIntent>
    {
        VKGuard.NotNull(builder);

        IntentFeature.Register(builder, transform);

        if (typeof(TIntent) != typeof(VKDefaultTurnIntent))
        {
            for (var i = builder.Services.Count - 1; i >= 0; i--)
            {
                var descriptor = builder.Services[i];
                if (descriptor.ServiceType == typeof(IVKPsychePipelineStage)
                    && descriptor.ImplementationType == typeof(IntentPipelineStage<VKDefaultTurnIntent>))
                {
                    builder.Services.RemoveAt(i);
                }
            }
        }

        builder.Services.TryAddSingleton<IVKIntentPlan<TIntent>>(_ => TIntent.Plan);
        builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, IntentPipelineStage<TIntent>>());
        return builder;
    }

    /// <summary>
    /// Registers a host <see cref="IVKIntentTurnApplier{TIntent}"/> callback invoked after intent evaluation.
    /// </summary>
    public static IVKAICortexBuilder WithIntentTurnApplier<TIntent, TApplier>(this IVKAICortexBuilder builder)
        where TIntent : class
        where TApplier : class, IVKIntentTurnApplier<TIntent>
    {
        VKGuard.NotNull(builder);
        builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKIntentTurnApplier<TIntent>, TApplier>());
        return builder;
    }
}
