using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.CircuitBreaker.Internal;
using VK.Blocks.Resilience.Common.Internal;
using VK.Blocks.Resilience.Retry.Internal;

namespace VK.Blocks.Resilience;

/// <summary>
/// A marker type for the VK.Blocks.Resilience building block.
/// Follows [AP.01], [AP.02], [BB.02], [BB.03].
/// </summary>
[VKBlockMarker(Dependencies = [typeof(VKCoreBlock)])]
public sealed partial class VKResilienceBlock
{
    static partial void RegisterBlockCustom(IVKResilienceBuilder builder)
    {
        var services = builder.Services;

        // Thin-contract unified executor (Tier: Provided default per ARCH-05)
        services.TryAddSingleton<IVKResilienceExecutor, DefaultResilienceExecutor>();

        // Default options registrations
        services.TryAddSingleton(new VKRetryOptions());
        services.TryAddSingleton(new VKTimeoutOptions());
        services.TryAddSingleton(new VKCircuitBreakerOptions());

        // Strategy Executors & Limiters
        services.TryAddSingleton<IVKRetryBudget, DefaultRetryBudget>();
        services.TryAddSingleton<IVKCircuitBreaker, DefaultCircuitBreaker>();

        // Central Registry with lazily seeded standard resilience pipelines
        services.TryAddSingleton<IVKPolicyRegistry>(sp =>
        {
            var registry = new DefaultPolicyRegistry(sp);
            SeedStandardPipelines(registry, sp);
            return registry;
        });

        // Health Checks
        services.TryAddSingleton<VKResilienceHealthCheck>();
    }

    private static void SeedStandardPipelines(DefaultPolicyRegistry registry, IServiceProvider sp)
    {
        // [CS.07] Optional retry budget resolution with documented null fallback when custom registrations omit it.
        var retryBudget = sp.GetService<IVKRetryBudget>();
        var retryOptions = sp.GetService<VKRetryOptions>() ?? new VKRetryOptions();
        var timeoutOptions = sp.GetService<VKTimeoutOptions>() ?? new VKTimeoutOptions();
        var cbOptions = sp.GetService<VKCircuitBreakerOptions>() ?? new VKCircuitBreakerOptions();

        TimeSpan totalTimeout = timeoutOptions.TotalTimeout ?? timeoutOptions.Duration;
        TimeSpan attemptTimeout = timeoutOptions.AttemptTimeout ?? TimeSpan.FromSeconds(10);
        if (attemptTimeout > totalTimeout)
        {
            attemptTimeout = totalTimeout;
        }

        registry.GetOrAddPipeline(VKResiliencePipelines.Default, builder => builder
            .AddTotalTimeout(totalTimeout)
            .AddRetry(
                backoffType: retryOptions.BackoffType,
                maxRetries: retryOptions.MaxRetries,
                initialDelay: retryOptions.InitialDelay,
                backoffMultiplier: retryOptions.BackoffMultiplier,
                useJitter: retryOptions.UseJitter,
                maxDelay: retryOptions.MaxDelay,
                shouldRetry: IsTransientPipelineError,
                retryBudget: retryOptions.EnableRetryBudget ? retryBudget : null)
            .AddCircuitBreaker(
                circuitBreakerKey: "default",
                durationOfBreak: cbOptions.DurationOfBreak,
                minimumThroughput: cbOptions.MinimumThroughput,
                failureRatio: cbOptions.FailureThreshold,
                halfOpenPermittedCalls: cbOptions.PermittedNumberOfCallsInHalfOpenState)
            .AddAttemptTimeout(attemptTimeout)
            .Build());

        registry.GetOrAddPipeline(VKResiliencePipelines.Http, builder => builder
            .AddTotalTimeout(TimeSpan.FromSeconds(30))
            .AddRetry(
                backoffType: VKRetryBackoffType.Exponential,
                maxRetries: 3,
                initialDelay: TimeSpan.FromMilliseconds(500),
                useJitter: true,
                shouldRetry: IsTransientPipelineError)
            .AddCircuitBreaker(
                circuitBreakerKey: "http",
                durationOfBreak: TimeSpan.FromSeconds(30),
                minimumThroughput: 10,
                failureRatio: 0.5)
            .AddAttemptTimeout(TimeSpan.FromSeconds(10))
            .Build());

        registry.GetOrAddPipeline(VKResiliencePipelines.Database, builder => builder
            .AddTotalTimeout(TimeSpan.FromSeconds(30))
            .AddRetry(
                backoffType: VKRetryBackoffType.Exponential,
                maxRetries: 3,
                initialDelay: TimeSpan.FromMilliseconds(100),
                useJitter: true,
                shouldRetry: IsTransientPipelineError)
            .AddCircuitBreaker(
                circuitBreakerKey: "database",
                durationOfBreak: TimeSpan.FromSeconds(15),
                minimumThroughput: 10,
                failureRatio: 0.5)
            .AddAttemptTimeout(TimeSpan.FromSeconds(10))
            .Build());

        registry.GetOrAddPipeline(VKResiliencePipelines.Cache, builder => builder
            .AddTotalTimeout(TimeSpan.FromSeconds(2))
            .AddRetry(
                backoffType: VKRetryBackoffType.Constant,
                maxRetries: 1,
                initialDelay: TimeSpan.FromMilliseconds(50),
                useJitter: false,
                shouldRetry: IsTransientPipelineError)
            .Build());
    }

    private static bool IsTransientPipelineError(VKError error) =>
        error.Type is not (VKErrorType.Validation
            or VKErrorType.NotFound
            or VKErrorType.Conflict
            or VKErrorType.Unauthorized
            or VKErrorType.Forbidden
            or VKErrorType.PreconditionFailed)
        && error.Code != VKResilienceErrors.CircuitBreakerIsolated.Code;
}
