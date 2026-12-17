using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using VK.Blocks.AI.Vestige.Capture.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Health check reporting Degraded when the capture queue utilization exceeds threshold or consecutive batch writes fail.
/// </summary>
public sealed class VKAIVestigeHealthCheck : IHealthCheck
{
    private readonly VestigeRuntimeHealthState _state;
    private readonly VKAICaptureOptions _options;

    internal VKAIVestigeHealthCheck(
        VestigeRuntimeHealthState state,
        VKAICaptureOptions options)
    {
        _state = VKGuard.NotNull(state);
        _options = VKGuard.NotNull(options);
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        long depth = _state.CurrentDepth;
        int capacity = _state.QueueCapacity;
        double utilization = _state.QueueUtilization;
        int consecutiveFailures = _state.ConsecutiveWriteFailures;

        var data = new Dictionary<string, object>
        {
            ["QueueDepth"] = depth,
            ["QueueCapacity"] = capacity,
            ["QueueUtilization"] = utilization,
            ["HighWatermark"] = _state.HighWatermark,
            ["TotalDropped"] = _state.TotalDropped,
            ["ConsecutiveWriteFailures"] = consecutiveFailures
        };

        if (consecutiveFailures >= _options.DegradedConsecutiveFailuresThreshold)
        {
            return Task.FromResult(HealthCheckResult.Degraded(
                $"AI.Vestige has {consecutiveFailures} consecutive batch write failure(s).",
                data: data));
        }

        if (utilization >= _options.DegradedQueueUtilizationThreshold)
        {
            return Task.FromResult(HealthCheckResult.Degraded(
                $"AI.Vestige capture queue utilization is {utilization:P0} ({depth}/{capacity}).",
                data: data));
        }

        return Task.FromResult(HealthCheckResult.Healthy(
            $"AI.Vestige capture queue is healthy ({depth}/{capacity}).",
            data: data));
    }
}
