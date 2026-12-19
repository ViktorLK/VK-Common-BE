using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience.Diagnostics.Internal;

/// <summary>
/// Partial class for resilience diagnostics implementation.
/// Follows [OR.01] and [BB.04].
/// </summary>
[VKBlockDiagnostics<VKResilienceBlock>]
internal static partial class ResilienceDiagnostics
{
    private static readonly Counter<long> _strategyExecutions;
    private static readonly Histogram<double> _pipelineExecutionDuration;
    private static readonly Counter<long> _retryAttempts;
    private static readonly Counter<long> _rejections;
    private static readonly UpDownCounter<long> _openCircuitBreakers;

    static ResilienceDiagnostics()
    {
        _strategyExecutions = Meter.CreateCounter<long>(
            VKResilienceDiagnosticsConstants.StrategyExecutionCount,
            "count",
            "Total number of resilience strategy executions");

        _pipelineExecutionDuration = Meter.CreateHistogram<double>(
            VKResilienceDiagnosticsConstants.PipelineExecutionDuration,
            "ms",
            "Duration of resilience pipeline executions in milliseconds");

        _retryAttempts = Meter.CreateCounter<long>(
            VKResilienceDiagnosticsConstants.RetryAttemptCount,
            "count",
            "Total number of resilience retry attempts");

        _rejections = Meter.CreateCounter<long>(
            VKResilienceDiagnosticsConstants.RejectionCount,
            "count",
            "Total number of resilience strategy rejections");

        _openCircuitBreakers = Meter.CreateUpDownCounter<long>(
            VKResilienceDiagnosticsConstants.CircuitBreakerOpenCount,
            "count",
            "Number of circuit breakers currently in open or isolated state");
    }

    internal static Activity? StartActivity(string name) => Source.StartActivity(name);

    internal static void RecordStrategyExecution(string strategyName, bool success)
    {
        _strategyExecutions.Add(1, new TagList
        {
            { "strategy", strategyName },
            { "success", success }
        });
    }

    internal static void RecordPipelineDuration(string pipelineName, double durationMs, bool success)
    {
        _pipelineExecutionDuration.Record(durationMs, new TagList
        {
            { "pipeline", pipelineName },
            { "success", success }
        });
    }

    internal static void RecordRetryAttempt(string strategyName, int attempt)
    {
        _retryAttempts.Add(1, new TagList
        {
            { "strategy", strategyName },
            { "attempt", attempt }
        });
    }

    internal static void RecordRejection(string strategyName, string? key = null)
    {
        _ = key;
        TagList tags = new()
        {
            { "strategy", strategyName }
        };

        _rejections.Add(1, tags);
    }

    internal static void RecordCircuitStateChange(int delta)
    {
        if (delta != 0)
        {
            _openCircuitBreakers.Add(delta);
        }
    }

    [LoggerMessage(
        EventId = 5001,
        Level = LogLevel.Information,
        Message = "Resilience strategy '{Strategy}' executed. Success: {Success}, OperationKey: '{OperationKey}', TraceId: '{TraceId}'")]
    internal static partial void LogStrategyExecuted(
        this ILogger logger,
        string strategy,
        bool success,
        string operationKey,
        string? traceId);

    [LoggerMessage(
        EventId = 5002,
        Level = LogLevel.Warning,
        Message = "Circuit breaker tripped for key '{Key}' for {DurationSeconds}s. TraceId: '{TraceId}'")]
    internal static partial void LogCircuitBreakerTripped(
        this ILogger logger,
        string key,
        double durationSeconds,
        string? traceId);

    [LoggerMessage(
        EventId = 5003,
        Level = LogLevel.Information,
        Message = "Circuit breaker reset for key '{Key}'. TraceId: '{TraceId}'")]
    internal static partial void LogCircuitBreakerReset(
        this ILogger logger,
        string key,
        string? traceId);

    [LoggerMessage(
        EventId = 5004,
        Level = LogLevel.Warning,
        Message = "Retry attempt #{Attempt} after {DelayMs}ms delay due to error '{ErrorCode}'. TraceId: '{TraceId}'")]
    internal static partial void LogRetryAttempt(
        this ILogger logger,
        int attempt,
        double delayMs,
        string errorCode,
        string? traceId);

    [LoggerMessage(
        EventId = 5005,
        Level = LogLevel.Warning,
        Message = "Timeout triggered after {DurationMs}ms. TraceId: '{TraceId}'")]
    internal static partial void LogTimeoutTriggered(
        this ILogger logger,
        double durationMs,
        string? traceId);

    [LoggerMessage(
        EventId = 5006,
        Level = LogLevel.Warning,
        Message = "Rate limit exceeded for key '{Key}'. TraceId: '{TraceId}'")]
    internal static partial void LogRateLimitExceeded(
        this ILogger logger,
        string key,
        string? traceId);

    [LoggerMessage(
        EventId = 5007,
        Level = LogLevel.Warning,
        Message = "Resilience pipeline '{PipelineName}' failed for operation '{OperationKey}' with error '{ErrorCode}'. TraceId: '{TraceId}'")]
    internal static partial void LogPipelineFailed(
        this ILogger logger,
        string pipelineName,
        string operationKey,
        string errorCode,
        string? traceId);

    [LoggerMessage(
        EventId = 5008,
        Level = LogLevel.Warning,
        Message = "Bulkhead capacity exceeded for key '{Key}'. TraceId: '{TraceId}'")]
    internal static partial void LogBulkheadRejected(
        this ILogger logger,
        string key,
        string? traceId);

    [LoggerMessage(
        EventId = 5009,
        Level = LogLevel.Warning,
        Message = "Fallback invoked for operation '{OperationKey}' due to error '{ErrorCode}'. TraceId: '{TraceId}'")]
    internal static partial void LogFallbackExecuted(
        this ILogger logger,
        string operationKey,
        string errorCode,
        string? traceId);

    [LoggerMessage(
        EventId = 5010,
        Level = LogLevel.Warning,
        Message = "Chaos policy injected '{InjectionKind}' for operation '{OperationKey}'. TraceId: '{TraceId}'")]
    internal static partial void LogChaosInjected(
        this ILogger logger,
        string injectionKind,
        string operationKey,
        string? traceId);

    [LoggerMessage(
        EventId = 5011,
        Level = LogLevel.Warning,
        Message = "Circuit breaker isolated for key '{Key}' with reason '{Reason}'. TraceId: '{TraceId}'")]
    internal static partial void LogCircuitBreakerIsolated(
        this ILogger logger,
        string key,
        string? reason,
        string? traceId);
}
