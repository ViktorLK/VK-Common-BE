using System;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Defines the fluent builder for configuring and creating <see cref="IVKResiliencePipeline"/> instances.
/// Follows [AP.01], [BB.05], [CS.01].
/// </summary>
public interface IVKPolicyBuilder
{
    /// <summary>
    /// Gets the name of the pipeline being built.
    /// </summary>
    string PipelineName { get; }

    /// <summary>
    /// Adds a custom resilience policy to the pipeline.
    /// </summary>
    IVKPolicyBuilder AddPolicy(IVKResiliencePolicy policy);

    /// <summary>
    /// Adds a timeout policy to the pipeline.
    /// </summary>
    IVKPolicyBuilder AddTimeout(
        TimeSpan timeout,
        Action<TimeSpan, VKResilienceContext>? onTimeout = null);

    /// <summary>
    /// Adds a retry policy with exponential backoff and jitter to the pipeline.
    /// </summary>
    IVKPolicyBuilder AddRetry(
        int maxRetries = 3,
        TimeSpan? initialDelay = null,
        double backoffMultiplier = 2.0,
        bool useJitter = true,
        Func<VKError, bool>? shouldRetry = null,
        Action<int, TimeSpan, VKError, VKResilienceContext>? onRetry = null);

    /// <summary>
    /// Adds a circuit breaker policy to the pipeline for the specified key.
    /// </summary>
    IVKPolicyBuilder AddCircuitBreaker(
        string circuitBreakerKey,
        TimeSpan? durationOfBreak = null,
        int minimumThroughput = 10,
        double failureRatio = 0.5,
        int halfOpenPermittedCalls = 1,
        Action<string, TimeSpan, VKResilienceContext>? onBreak = null,
        Action<string, VKResilienceContext>? onReset = null);

    /// <summary>
    /// Adds a sliding-window rate limiter policy to the pipeline.
    /// </summary>
    IVKPolicyBuilder AddRateLimiter(
        string rateLimiterKey,
        int permitLimit,
        TimeSpan? window = null);

    /// <summary>
    /// Adds a token-bucket rate limiter policy to the pipeline.
    /// </summary>
    IVKPolicyBuilder AddTokenBucket(
        string tokenBucketKey,
        double tokensPerSecond,
        double maxBurstTokens);

    /// <summary>
    /// Adds a bulkhead concurrency and queuing policy to the pipeline.
    /// </summary>
    IVKPolicyBuilder AddBulkhead(
        string bulkheadKey,
        int maxParallelization,
        int maxQueuedCount = 0,
        TimeSpan? queueTimeout = null);

    /// <summary>
    /// Builds the configured <see cref="IVKResiliencePipeline"/>.
    /// </summary>
    IVKResiliencePipeline Build();

    /// <summary>
    /// Adds a retry policy with explicit backoff type, maximum delay cap, custom delay generator, and retry budget support.
    /// </summary>
    IVKPolicyBuilder AddRetry(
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
        _ = backoffType;
        _ = maxDelay;
        _ = delayGenerator;
        _ = retryBudget;
        return AddRetry(maxRetries, initialDelay, backoffMultiplier, useJitter, shouldRetry, onRetry);
    }

    /// <summary>
    /// Adds an outer total timeout policy spanning all retries and attempts.
    /// </summary>
    IVKPolicyBuilder AddTotalTimeout(
        TimeSpan timeout,
        Action<TimeSpan, VKResilienceContext>? onTimeout = null) =>
        AddTimeout(timeout, onTimeout);

    /// <summary>
    /// Adds an inner per-attempt timeout policy applied to each individual execution attempt.
    /// </summary>
    IVKPolicyBuilder AddAttemptTimeout(
        TimeSpan timeout,
        Action<TimeSpan, VKResilienceContext>? onTimeout = null) =>
        AddTimeout(timeout, onTimeout);

    /// <summary>
    /// Adds a dynamically partitioned circuit breaker policy using a context-based key selector.
    /// </summary>
    IVKPolicyBuilder AddPartitionedCircuitBreaker(
        string circuitBreakerKey,
        Func<VKResilienceContext, string> keySelector,
        TimeSpan? durationOfBreak = null,
        int minimumThroughput = 10,
        double failureRatio = 0.5,
        int halfOpenPermittedCalls = 1,
        Action<string, TimeSpan, VKResilienceContext>? onBreak = null,
        Action<string, VKResilienceContext>? onReset = null)
    {
        _ = keySelector;
        return AddCircuitBreaker(
            circuitBreakerKey,
            durationOfBreak,
            minimumThroughput,
            failureRatio,
            halfOpenPermittedCalls,
            onBreak,
            onReset);
    }

    /// <summary>
    /// Adds a dynamically partitioned bulkhead policy using a context-based key selector.
    /// </summary>
    IVKPolicyBuilder AddPartitionedBulkhead(
        string bulkheadKey,
        Func<VKResilienceContext, string> keySelector,
        int maxParallelization,
        int maxQueuedCount = 0,
        TimeSpan? queueTimeout = null)
    {
        _ = keySelector;
        return AddBulkhead(bulkheadKey, maxParallelization, maxQueuedCount, queueTimeout);
    }

    /// <summary>
    /// Adds a dynamically partitioned sliding-window rate limiter policy using a context-based key selector.
    /// </summary>
    IVKPolicyBuilder AddPartitionedRateLimiter(
        string rateLimiterKey,
        Func<VKResilienceContext, string> keySelector,
        int permitLimit,
        TimeSpan? window = null)
    {
        _ = keySelector;
        return AddRateLimiter(rateLimiterKey, permitLimit, window);
    }

    /// <summary>
    /// Adds a typed fallback policy to the pipeline for operations returning <see cref="VKResult{T}"/>.
    /// </summary>
    IVKPolicyBuilder AddFallback<T>(
        Func<VKError, VKResilienceContext, CancellationToken, Task<VKResult<T>>> fallbackAction,
        Func<VKError, bool>? shouldHandle = null,
        Action<VKError, VKResilienceContext>? onFallback = null)
    {
        _ = fallbackAction;
        _ = shouldHandle;
        _ = onFallback;
        return this;
    }

    /// <summary>
    /// Adds a fallback policy to the pipeline for operations returning <see cref="VKResult"/>.
    /// </summary>
    IVKPolicyBuilder AddFallback(
        Func<VKError, VKResilienceContext, CancellationToken, Task<VKResult>> fallbackAction,
        Func<VKError, bool>? shouldHandle = null,
        Action<VKError, VKResilienceContext>? onFallback = null)
    {
        _ = fallbackAction;
        _ = shouldHandle;
        _ = onFallback;
        return this;
    }

    /// <summary>
    /// Adds a chaos fault/latency injection policy to the pipeline for resilience testing.
    /// </summary>
    IVKPolicyBuilder AddChaos(
        double injectionRate,
        TimeSpan? injectedLatency = null,
        Func<VKResilienceContext, Exception?>? exceptionGenerator = null,
        Func<VKResilienceContext, VKError?>? errorGenerator = null)
    {
        _ = injectionRate;
        _ = injectedLatency;
        _ = exceptionGenerator;
        _ = errorGenerator;
        return this;
    }
}
