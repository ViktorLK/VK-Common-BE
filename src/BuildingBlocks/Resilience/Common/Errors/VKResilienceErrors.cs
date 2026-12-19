using System.Collections.Generic;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Predefined error constants and factory helpers for the Resilience building block.
/// Follows [CS.01].
/// </summary>
public static class VKResilienceErrors
{
    /// <summary>
    /// Operation timed out.
    /// </summary>
    public static readonly VKError Timeout = new("Resilience.Timeout", "The operation timed out.");

    /// <summary>
    /// Operation execution failed.
    /// </summary>
    public static readonly VKError ExecutionFailed = new("Resilience.ExecutionFailed", "The operation execution failed.");

    /// <summary>
    /// Retry attempts exhausted.
    /// </summary>
    public static readonly VKError RetryExhausted = new("Resilience.RetryExhausted", "Retry attempts exhausted.");

    /// <summary>
    /// Fallback execution failed.
    /// </summary>
    public static readonly VKError FallbackFailed = new("Resilience.FallbackFailed", "Primary and fallback actions failed.");

    /// <summary>
    /// Circuit breaker is open.
    /// </summary>
    public static readonly VKError CircuitBreakerOpen = new("Resilience.CircuitBreakerOpen", "Circuit breaker is open for the specified key.");

    /// <summary>
    /// Circuit breaker is isolated.
    /// </summary>
    public static readonly VKError CircuitBreakerIsolated = new(
        "Resilience.CircuitBreakerIsolated",
        "Circuit breaker is manually isolated for the specified key.",
        VKErrorType.ServiceUnavailable);

    /// <summary>
    /// Retry budget exhausted.
    /// </summary>
    public static readonly VKError RetryBudgetExhausted = new(
        "Resilience.RetryBudgetExhausted",
        "Retry budget exhausted; additional retry attempts are not permitted.",
        VKErrorType.TooManyRequests);

    /// <summary>
    /// Streaming failed after the first chunk was committed.
    /// </summary>
    public static readonly VKError StreamingAlreadyCommitted = new(
        "Resilience.StreamingAlreadyCommitted",
        "Streaming operation failed after the first chunk was already committed.",
        VKErrorType.Failure);

    /// <summary>
    /// Chaos fault injected.
    /// </summary>
    public static readonly VKError ChaosInjectedFault = new(
        "Resilience.ChaosInjectedFault",
        "A chaos fault was injected into the resilience pipeline.",
        VKErrorType.Failure);

    /// <summary>
    /// Rate limit exceeded.
    /// </summary>
    public static readonly VKError RateLimitExceeded = new("Resilience.RateLimitExceeded", "Rate limit exceeded for the specified key.");

    /// <summary>
    /// Bulkhead concurrency limit exceeded.
    /// </summary>
    public static readonly VKError BulkheadExceeded = new("Resilience.BulkheadExceeded", "Bulkhead concurrency capacity exceeded for the specified key.");

    /// <summary>
    /// Concurrency execution capacity exceeded.
    /// </summary>
    public static readonly VKError ConcurrencyRejected = new("Resilience.ConcurrencyRejected", "Concurrency execution capacity exceeded.");

    /// <summary>
    /// Specified resilience pipeline was not found in DI registry.
    /// </summary>
    public static readonly VKError PipelineNotFound = new("Resilience.PipelineNotFound", "Resilience pipeline was not found.");

    /// <summary>
    /// Creates a timeout error with specific duration details.
    /// </summary>
    public static VKError CreateTimeout(double durationMs) =>
        new("Resilience.Timeout", $"Operation timed out after {durationMs}ms.");

    /// <summary>
    /// Creates an execution failure error with message details.
    /// </summary>
    public static VKError CreateExecutionFailed(string message) =>
        new("Resilience.ExecutionFailed", message);

    /// <summary>
    /// Creates a retry exhausted error with message details.
    /// </summary>
    public static VKError CreateRetryExhausted(string? message) =>
        new("Resilience.RetryExhausted", message ?? "Retry attempts exhausted.");

    /// <summary>
    /// Creates a fallback failed error with message details.
    /// </summary>
    public static VKError CreateFallbackFailed(string fallbackMessage) =>
        new("Resilience.FallbackFailed", $"Primary and fallback actions failed: {fallbackMessage}");

    /// <summary>
    /// Creates a rate limit exceeded error with optional retry-after duration in milliseconds.
    /// </summary>
    public static VKError CreateRateLimitExceeded(double? retryAfterMs = null)
    {
        if (!retryAfterMs.HasValue)
        {
            return RateLimitExceeded;
        }

        return new VKError(
            "Resilience.RateLimitExceeded",
            $"Rate limit exceeded for the specified key. Retry after {retryAfterMs.Value:0.###}ms.",
            VKErrorType.TooManyRequests,
            new Dictionary<string, object> { ["RetryAfterMs"] = retryAfterMs.Value });
    }
}
