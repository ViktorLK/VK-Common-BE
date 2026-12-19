using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Bulkhead.Internal;
using VK.Blocks.Resilience.Chaos.Internal;
using VK.Blocks.Resilience.CircuitBreaker.Internal;
using VK.Blocks.Resilience.Fallback.Internal;
using VK.Blocks.Resilience.RateLimiting.Internal;
using VK.Blocks.Resilience.Retry.Internal;
using VK.Blocks.Resilience.Timeout.Internal;

namespace VK.Blocks.Resilience.Common.Internal;

// [AP.01] sealed
internal sealed class DefaultPolicyBuilder : IVKPolicyBuilder
{
    private readonly List<IVKResiliencePolicy> _policies = new();
    private readonly IServiceProvider _serviceProvider;

    public string PipelineName { get; }

    public DefaultPolicyBuilder(string pipelineName, IServiceProvider serviceProvider)
    {
        PipelineName = VKGuard.NotNullOrWhiteSpace(pipelineName);
        _serviceProvider = VKGuard.NotNull(serviceProvider);
    }

    public IVKPolicyBuilder AddPolicy(IVKResiliencePolicy policy)
    {
        VKGuard.NotNull(policy);
        _policies.Add(policy);
        return this;
    }

    public IVKPolicyBuilder AddTimeout(
        TimeSpan timeout,
        Action<TimeSpan, VKResilienceContext>? onTimeout = null)
    {
        _policies.Add(new TimeoutResiliencePolicy(
            timeout,
            onTimeout,
            timeProvider: GetTimeProvider(),
            logger: GetLogger<TimeoutResiliencePolicy>()));
        return this;
    }

    public IVKPolicyBuilder AddTotalTimeout(
        TimeSpan timeout,
        Action<TimeSpan, VKResilienceContext>? onTimeout = null)
    {
        _policies.Add(new TimeoutResiliencePolicy(
            timeout,
            onTimeout,
            timeProvider: GetTimeProvider(),
            logger: GetLogger<TimeoutResiliencePolicy>(),
            order: 50,
            strategyName: "TotalTimeout"));
        return this;
    }

    public IVKPolicyBuilder AddAttemptTimeout(
        TimeSpan timeout,
        Action<TimeSpan, VKResilienceContext>? onTimeout = null)
    {
        _policies.Add(new TimeoutResiliencePolicy(
            timeout,
            onTimeout,
            timeProvider: GetTimeProvider(),
            logger: GetLogger<TimeoutResiliencePolicy>(),
            order: 350,
            strategyName: "AttemptTimeout"));
        return this;
    }

    public IVKPolicyBuilder AddRetry(
        int maxRetries = 3,
        TimeSpan? initialDelay = null,
        double backoffMultiplier = 2.0,
        bool useJitter = true,
        Func<VKError, bool>? shouldRetry = null,
        Action<int, TimeSpan, VKError, VKResilienceContext>? onRetry = null)
    {
        _policies.Add(new RetryResiliencePolicy(
            maxRetries,
            initialDelay,
            backoffMultiplier,
            useJitter,
            shouldRetry,
            onRetry,
            retryBudget: ResolveRetryBudget(),
            timeProvider: GetTimeProvider(),
            logger: GetLogger<RetryResiliencePolicy>()));
        return this;
    }

    public IVKPolicyBuilder AddRetry(
        VKRetryBackoffType? backoffType,
        int maxRetries = 3,
        TimeSpan? initialDelay = null,
        double backoffMultiplier = 2.0,
        bool useJitter = true,
        TimeSpan? maxDelay = null,
        Func<VKError, bool>? shouldRetry = null,
        Action<int, TimeSpan, VKError, VKResilienceContext>? onRetry = null,
        Func<int, VKError, TimeSpan?>? delayGenerator = null,
        IVKRetryBudget? retryBudget = null)
    {
        _policies.Add(new RetryResiliencePolicy(
            maxRetries,
            initialDelay,
            backoffMultiplier,
            useJitter,
            shouldRetry,
            onRetry,
            order: 200,
            backoffType: backoffType,
            maxDelay: maxDelay,
            delayGenerator: delayGenerator,
            retryBudget: ResolveRetryBudget(retryBudget),
            timeProvider: GetTimeProvider(),
            logger: GetLogger<RetryResiliencePolicy>()));
        return this;
    }

    public IVKPolicyBuilder AddCircuitBreaker(
        string circuitBreakerKey,
        TimeSpan? durationOfBreak = null,
        int minimumThroughput = 10,
        double failureRatio = 0.5,
        int halfOpenPermittedCalls = 1,
        Action<string, TimeSpan, VKResilienceContext>? onBreak = null,
        Action<string, VKResilienceContext>? onReset = null)
    {
        var circuitBreaker = _serviceProvider.GetRequiredService<IVKCircuitBreaker>();
        _policies.Add(new CircuitBreakerResiliencePolicy(
            circuitBreakerKey,
            durationOfBreak,
            minimumThroughput,
            failureRatio,
            halfOpenPermittedCalls,
            onBreak,
            onReset,
            circuitBreaker,
            timeProvider: GetTimeProvider()));
        return this;
    }

    public IVKPolicyBuilder AddPartitionedCircuitBreaker(
        string circuitBreakerKey,
        Func<VKResilienceContext, string> keySelector,
        TimeSpan? durationOfBreak = null,
        int minimumThroughput = 10,
        double failureRatio = 0.5,
        int halfOpenPermittedCalls = 1,
        Action<string, TimeSpan, VKResilienceContext>? onBreak = null,
        Action<string, VKResilienceContext>? onReset = null)
    {
        VKGuard.NotNull(keySelector);
        var circuitBreaker = _serviceProvider.GetRequiredService<IVKCircuitBreaker>();
        _policies.Add(new CircuitBreakerResiliencePolicy(
            circuitBreakerKey,
            durationOfBreak,
            minimumThroughput,
            failureRatio,
            halfOpenPermittedCalls,
            onBreak,
            onReset,
            circuitBreaker,
            order: 300,
            keySelector: keySelector,
            timeProvider: GetTimeProvider()));
        return this;
    }

    public IVKPolicyBuilder AddRateLimiter(
        string rateLimiterKey,
        int permitLimit,
        TimeSpan? window = null)
    {
        _policies.Add(new RateLimiterResiliencePolicy(
            rateLimiterKey,
            permitLimit,
            window,
            timeProvider: GetTimeProvider(),
            logger: GetLogger<RateLimiterResiliencePolicy>()));
        return this;
    }

    public IVKPolicyBuilder AddPartitionedRateLimiter(
        string rateLimiterKey,
        Func<VKResilienceContext, string> keySelector,
        int permitLimit,
        TimeSpan? window = null)
    {
        VKGuard.NotNull(keySelector);
        _policies.Add(new RateLimiterResiliencePolicy(
            rateLimiterKey,
            permitLimit,
            window,
            order: 400,
            keySelector: keySelector,
            timeProvider: GetTimeProvider(),
            logger: GetLogger<RateLimiterResiliencePolicy>()));
        return this;
    }

    public IVKPolicyBuilder AddTokenBucket(
        string tokenBucketKey,
        double tokensPerSecond,
        double maxBurstTokens)
    {
        _policies.Add(new TokenBucketResiliencePolicy(
            tokenBucketKey,
            tokensPerSecond,
            maxBurstTokens,
            tokens: 1.0,
            maxWaitDuration: null,
            order: 450,
            keySelector: null,
            logger: GetLogger<TokenBucketResiliencePolicy>()));
        return this;
    }

    public IVKPolicyBuilder AddBulkhead(
        string bulkheadKey,
        int maxParallelization,
        int maxQueuedCount = 0,
        TimeSpan? queueTimeout = null)
    {
        _policies.Add(new BulkheadResiliencePolicy(
            bulkheadKey,
            maxParallelization,
            maxQueuedCount,
            queueTimeout,
            timeProvider: GetTimeProvider(),
            logger: GetLogger<BulkheadResiliencePolicy>()));
        return this;
    }

    public IVKPolicyBuilder AddPartitionedBulkhead(
        string bulkheadKey,
        Func<VKResilienceContext, string> keySelector,
        int maxParallelization,
        int maxQueuedCount = 0,
        TimeSpan? queueTimeout = null)
    {
        VKGuard.NotNull(keySelector);
        _policies.Add(new BulkheadResiliencePolicy(
            bulkheadKey,
            maxParallelization,
            maxQueuedCount,
            queueTimeout,
            order: 500,
            keySelector: keySelector,
            timeProvider: GetTimeProvider(),
            logger: GetLogger<BulkheadResiliencePolicy>()));
        return this;
    }

    public IVKPolicyBuilder AddFallback<T>(
        Func<VKError, VKResilienceContext, CancellationToken, Task<VKResult<T>>> fallbackAction,
        Func<VKError, bool>? shouldHandle = null,
        Action<VKError, VKResilienceContext>? onFallback = null)
    {
        VKGuard.NotNull(fallbackAction);
        _policies.Add(new FallbackResiliencePolicy(
            boxedResultFallback: async (err, ctx, ct) => await fallbackAction(err, ctx, ct).ConfigureAwait(false),
            voidFallback: null,
            shouldHandle: shouldHandle,
            onFallback: onFallback,
            logger: GetLogger<FallbackResiliencePolicy>()));
        return this;
    }

    public IVKPolicyBuilder AddFallback(
        Func<VKError, VKResilienceContext, CancellationToken, Task<VKResult>> fallbackAction,
        Func<VKError, bool>? shouldHandle = null,
        Action<VKError, VKResilienceContext>? onFallback = null)
    {
        VKGuard.NotNull(fallbackAction);
        _policies.Add(new FallbackResiliencePolicy(
            boxedResultFallback: null,
            voidFallback: fallbackAction,
            shouldHandle: shouldHandle,
            onFallback: onFallback,
            logger: GetLogger<FallbackResiliencePolicy>()));
        return this;
    }

    public IVKPolicyBuilder AddChaos(
        double injectionRate,
        TimeSpan? injectedLatency = null,
        Func<VKResilienceContext, Exception?>? exceptionGenerator = null,
        Func<VKResilienceContext, VKError?>? errorGenerator = null)
    {
        _policies.Add(new ChaosResiliencePolicy(
            injectionRate: injectionRate,
            injectedLatency: injectedLatency,
            exceptionGenerator: exceptionGenerator,
            errorGenerator: errorGenerator,
            timeProvider: GetTimeProvider(),
            logger: GetLogger<ChaosResiliencePolicy>()));
        return this;
    }

    public IVKResiliencePipeline Build()
    {
        // [CS.07] Optional logger fallback for standalone DefaultPolicyBuilder usage.
        ILogger<DefaultResiliencePipeline> logger =
            _serviceProvider.GetService<ILogger<DefaultResiliencePipeline>>() ?? NullLogger<DefaultResiliencePipeline>.Instance;

        return new DefaultResiliencePipeline(PipelineName, _policies, GetTimeProvider(), logger);
    }

    // [CS.07] Optional TimeProvider fallback for minimal DI containers.
    private TimeProvider GetTimeProvider() =>
        _serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System;

    // [CS.07] Optional logger fallback when minimal DI containers omit logging.
    private ILogger GetLogger<T>() =>
        _serviceProvider.GetService<ILogger<T>>() ?? (ILogger)NullLogger<T>.Instance;

    // [CS.07] Optional retry budget resolution honoring VKRetryOptions.EnableRetryBudget when registered.
    private IVKRetryBudget? ResolveRetryBudget(IVKRetryBudget? explicitBudget = null)
    {
        if (explicitBudget is not null)
        {
            return explicitBudget;
        }

        var retryOptions = _serviceProvider.GetService<VKRetryOptions>();
        return retryOptions is null || retryOptions.EnableRetryBudget
            ? _serviceProvider.GetService<IVKRetryBudget>()
            : null;
    }
}
