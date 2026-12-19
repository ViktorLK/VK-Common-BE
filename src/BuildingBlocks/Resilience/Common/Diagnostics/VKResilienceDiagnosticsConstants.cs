namespace VK.Blocks.Resilience;

/// <summary>
/// Constants for resilience diagnostics.
/// </summary>
public static class VKResilienceDiagnosticsConstants
{
    /// <summary>
    /// The name of the pipeline execution duration metric.
    /// </summary>
    public const string PipelineExecutionDuration = "vk.resilience.pipeline.execution.duration";

    /// <summary>
    /// The name of the strategy execution count metric.
    /// </summary>
    public const string StrategyExecutionCount = "vk.resilience.strategy.execution.count";

    /// <summary>
    /// The name of the retry attempt count metric.
    /// </summary>
    public const string RetryAttemptCount = "vk.resilience.retry.attempt.count";

    /// <summary>
    /// The name of the resilience rejection count metric.
    /// </summary>
    public const string RejectionCount = "vk.resilience.rejection.count";

    /// <summary>
    /// The name of the open circuit breaker up-down counter metric.
    /// </summary>
    public const string CircuitBreakerOpenCount = "vk.resilience.circuit_breaker.open.count";
}
