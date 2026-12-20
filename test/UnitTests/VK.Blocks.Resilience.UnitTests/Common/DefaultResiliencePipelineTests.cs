using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using FluentAssertions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Bulkhead.Internal;
using VK.Blocks.Resilience.CircuitBreaker.Internal;
using VK.Blocks.Resilience.Common.Internal;
using VK.Blocks.Resilience.RateLimiting.Internal;
using VK.Blocks.Resilience.Retry.Internal;
using VK.Blocks.Resilience.Timeout.Internal;
using VK.Blocks.Resilience.UnitTests.Utilities;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Common;

/// <summary>
/// Unit tests for <see cref="DefaultResiliencePipeline"/>, <see cref="DefaultResilienceExecutor"/>,
/// streaming protection, policy composition order, error mapping, and OpenTelemetry observability.
/// Follows AP.01, CS.01, CS.03, and DL.01.
/// </summary>
public sealed class DefaultResiliencePipelineTests
{
    private sealed class PassthroughPolicy : IVKResiliencePolicy
    {
        public VKResilienceMetadata Metadata => new() { StrategyName = "Passthrough", Order = 1 };

        public async Task<VKResult<T>> ExecuteAsync<T>(
            Func<VKResilienceContext, CancellationToken, Task<VKResult<T>>> action,
            VKResilienceContext context,
            CancellationToken cancellationToken = default)
        {
            return await action(context, cancellationToken);
        }

        public async Task<VKResult> ExecuteAsync(
            Func<VKResilienceContext, CancellationToken, Task<VKResult>> action,
            VKResilienceContext context,
            CancellationToken cancellationToken = default)
        {
            return await action(context, cancellationToken);
        }
    }

    private sealed class TraceRecordingPolicy(string name, int order, List<string> trace) : IVKResiliencePolicy
    {
        public VKResilienceMetadata Metadata => new() { StrategyName = name, Order = order };

        public async Task<VKResult<T>> ExecuteAsync<T>(
            Func<VKResilienceContext, CancellationToken, Task<VKResult<T>>> action,
            VKResilienceContext context,
            CancellationToken cancellationToken = default)
        {
            trace.Add($"Enter:{name}");
            var result = await action(context, cancellationToken);
            trace.Add($"Exit:{name}");
            return result;
        }

        public async Task<VKResult> ExecuteAsync(
            Func<VKResilienceContext, CancellationToken, Task<VKResult>> action,
            VKResilienceContext context,
            CancellationToken cancellationToken = default)
        {
            trace.Add($"Enter:{name}");
            var result = await action(context, cancellationToken);
            trace.Add($"Exit:{name}");
            return result;
        }
    }

    [Fact]
    public async Task ExecuteAsync_WhenPipelineHasPolicies_ExecutesActionThroughPipeline()
    {
        // Arrange
        var pipeline = new DefaultResiliencePipeline("test-pipeline", new[] { new PassthroughPolicy() });
        var context = VKResilienceContext.Create("op-1", traceId: "trace-100");

        // Act
        var result = await pipeline.ExecuteAsync(
            (ctx, _) => Task.FromResult(VKResult.Success($"Executed-{ctx.OperationKey}")),
            context);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("Executed-op-1");
    }

    [Fact]
    public async Task ExecuteAsync_ExceptionBasedAction_WhenThrows_ReturnsFailureResult()
    {
        // Arrange
        var pipeline = new DefaultResiliencePipeline("test-pipeline-ex", new[] { new PassthroughPolicy() });

        // Act
        var result = await pipeline.ExecuteAsync<string>(
            (Func<CancellationToken, Task<string>>)(_ => throw new InvalidOperationException("Fatal pipeline error")));

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.FirstError.Code.Should().Be("Resilience.ExecutionFailed");
    }

    [Fact]
    public async Task ExecuteAsync_ComposedPipeline_ExecutesPoliciesInConfiguredOnionOrder()
    {
        // Arrange - Verify outer-to-inner wrapping order (TotalTimeout -> Fallback -> Retry -> CircuitBreaker -> Bulkhead -> AttemptTimeout)
        var trace = new List<string>();
        var pipeline = new DefaultResiliencePipeline(
            "composition-order",
            new IVKResiliencePolicy[]
            {
                new TraceRecordingPolicy("TotalTimeout", 50, trace),
                new TraceRecordingPolicy("Fallback", 100, trace),
                new TraceRecordingPolicy("Retry", 200, trace),
                new TraceRecordingPolicy("CircuitBreaker", 300, trace),
                new TraceRecordingPolicy("Bulkhead", 500, trace),
                new TraceRecordingPolicy("AttemptTimeout", 350, trace)
            });

        // Act
        var result = await pipeline.ExecuteAsync(
            (_, _) =>
            {
                trace.Add("Action");
                return Task.FromResult(VKResult.Success("ok"));
            },
            VKResilienceContext.Create("order-op"));

        // Assert
        result.IsSuccess.Should().BeTrue();
        trace.Should().Equal(
            "Enter:TotalTimeout",
            "Enter:Fallback",
            "Enter:Retry",
            "Enter:CircuitBreaker",
            "Enter:Bulkhead",
            "Enter:AttemptTimeout",
            "Action",
            "Exit:AttemptTimeout",
            "Exit:Bulkhead",
            "Exit:CircuitBreaker",
            "Exit:Retry",
            "Exit:Fallback",
            "Exit:TotalTimeout");
    }

    [Fact]
    public async Task ExecuteStreamingAsync_WhenFailsBeforeFirstChunk_RetriesAndStreamsAllChunks()
    {
        // Arrange
        var tp = new FakeTimeProvider { AutoAdvanceOnTimer = true };
        var pipeline = new DefaultResiliencePipeline(
            "stream-pre-first",
            new IVKResiliencePolicy[]
            {
                new RetryResiliencePolicy(2, TimeSpan.FromMilliseconds(10), 1.0, false, null, null, timeProvider: tp)
            },
            timeProvider: tp);

        int attempt = 0;
        var chunks = new List<VKResult<string>>();

        async IAsyncEnumerable<VKResult<string>> StreamChunksAsync([EnumeratorCancellation] CancellationToken ct)
        {
            attempt++;
            if (attempt == 1)
            {
                throw new InvalidOperationException("Pre-first-chunk failure");
            }

            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            yield return VKResult.Success("chunk-1");
            yield return VKResult.Success("chunk-2");
        }

        // Act
        var ctx = VKResilienceContext.Create("stream-op");
        await foreach (var item in pipeline.ExecuteStreamingAsync((_, ct) => StreamChunksAsync(ct), ctx))
        {
            chunks.Add(item);
        }

        // Assert
        attempt.Should().Be(2);
        ctx.FirstChunkCommitted.Should().BeTrue();
        chunks.Should().HaveCount(2);
        chunks.Select(c => c.Value).Should().Equal("chunk-1", "chunk-2");
    }

    [Fact]
    public async Task ExecuteStreamingAsync_WhenThrowsAfterFirstChunk_TerminatesWithoutRetryAndReportsToCircuitBreaker()
    {
        // Arrange
        var tp = new FakeTimeProvider { AutoAdvanceOnTimer = true };
        var breaker = new DefaultCircuitBreaker(
            new VKCircuitBreakerOptions
            {
                ConsecutiveFailureThreshold = 1,
                MinimumThroughput = 1,
                FailureThreshold = 0.5,
                DurationOfBreak = TimeSpan.FromSeconds(30)
            },
            tp);

        var pipeline = new DefaultResiliencePipeline(
            "stream-mid-throw",
            new IVKResiliencePolicy[]
            {
                new RetryResiliencePolicy(3, TimeSpan.FromMilliseconds(10), 1.0, false, null, null, timeProvider: tp),
                new CircuitBreakerResiliencePolicy("stream-cb-key", TimeSpan.FromSeconds(30), 1, 0.5, 1, null, null, breaker, timeProvider: tp)
            },
            timeProvider: tp);

        int attempts = 0;
        var received = new List<VKResult<string>>();

        async IAsyncEnumerable<VKResult<string>> StreamThenThrowAsync([EnumeratorCancellation] CancellationToken ct)
        {
            attempts++;
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            yield return VKResult.Success("chunk-1");
            throw new InvalidOperationException("Mid-stream socket reset");
        }

        // Act
        var ctx = VKResilienceContext.Create("stream-op");
        await foreach (var item in pipeline.ExecuteStreamingAsync((_, ct) => StreamThenThrowAsync(ct), ctx))
        {
            received.Add(item);
        }

        // Assert - Terminal after chunk-1 (no retry), and mid-stream failure reported to CircuitBreaker
        attempts.Should().Be(1);
        ctx.FirstChunkCommitted.Should().BeTrue();
        received.Should().HaveCount(2);
        received[0].IsSuccess.Should().BeTrue();
        received[0].Value.Should().Be("chunk-1");
        received[1].IsFailure.Should().BeTrue();
        received[1].FirstError.Should().Be(VKResilienceErrors.StreamingAlreadyCommitted);
        breaker.GetState("stream-cb-key").Should().Be(VKCircuitState.Open);
    }

    [Fact]
    public async Task ExecuteStreamingAsync_WhenReturnsFailureResultAfterFirstChunk_TerminatesImmediatelyAndReportsToCircuitBreaker()
    {
        // Arrange
        var tp = new FakeTimeProvider();
        var breaker = new DefaultCircuitBreaker(
            new VKCircuitBreakerOptions
            {
                ConsecutiveFailureThreshold = 1,
                MinimumThroughput = 1,
                FailureThreshold = 0.5,
                DurationOfBreak = TimeSpan.FromSeconds(30)
            },
            tp);

        var pipeline = new DefaultResiliencePipeline(
            "stream-mid-result-fail",
            new IVKResiliencePolicy[]
            {
                new CircuitBreakerResiliencePolicy("stream-cb-fail-result", TimeSpan.FromSeconds(30), 1, 0.5, 1, null, null, breaker, timeProvider: tp)
            },
            timeProvider: tp);

        var yieldedCount = 0;
        var received = new List<VKResult<string>>();

        async IAsyncEnumerable<VKResult<string>> StreamWithMidFailureResultAsync([EnumeratorCancellation] CancellationToken ct)
        {
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            yieldedCount++;
            yield return VKResult.Success("chunk-1");
            yieldedCount++;
            yield return VKResult.Failure<string>(new VKError("Stream.Corrupt", "corrupt frame"));
            yieldedCount++;
            yield return VKResult.Success("should-not-emit");
        }

        // Act
        await foreach (var item in pipeline.ExecuteStreamingAsync((_, ct) => StreamWithMidFailureResultAsync(ct), VKResilienceContext.Create("op")))
        {
            received.Add(item);
        }

        // Assert
        received.Should().HaveCount(2);
        received[0].Value.Should().Be("chunk-1");
        received[1].IsFailure.Should().BeTrue();
        received[1].FirstError.Code.Should().Be("Stream.Corrupt");
        yieldedCount.Should().Be(2);
        breaker.GetState("stream-cb-fail-result").Should().Be(VKCircuitState.Open);
    }

    [Fact]
    public async Task DefaultResilienceExecutor_ErrorMapping_MapsRejectionsAndPropagatesCallerCancel()
    {
        // Arrange
        var tp = new FakeTimeProvider();
        var registry = new DefaultPolicyRegistry(new MinimalServiceProvider());

        var breaker = new DefaultCircuitBreaker(new VKCircuitBreakerOptions { MinimumThroughput = 1, ConsecutiveFailureThreshold = 1 }, tp);
        breaker.RecordOutcome("open-cb", isSuccess: false);
        breaker.Isolate("iso-cb", "maintenance");

        var rlPolicy = new RateLimiterResiliencePolicy("rl-key", 1, TimeSpan.FromMinutes(1), timeProvider: tp);
        await rlPolicy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("seed")), VKResilienceContext.Create("seed"));

        var bhPolicy = new BulkheadResiliencePolicy("bh-key", 1, 0, null, timeProvider: tp);
        var bhEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bhRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bhHoldTask = bhPolicy.ExecuteAsync(
            async (_, _) =>
            {
                bhEntered.SetResult();
                await bhRelease.Task;
                return VKResult.Success("held");
            },
            VKResilienceContext.Create("hold"));
        await bhEntered.Task;

        var budget = new DefaultRetryBudget(new VKRetryOptions { RetryBudgetRatio = 0.0, MinRetriesPerSecond = 0 }, tp);

        registry.RegisterPipeline("p-cb-open", new DefaultResiliencePipeline("p-cb-open", new[]
        {
            new CircuitBreakerResiliencePolicy("open-cb", TimeSpan.FromSeconds(30), 1, 0.5, 1, null, null, breaker, timeProvider: tp)
        }, timeProvider: tp));
        registry.RegisterPipeline("p-cb-iso", new DefaultResiliencePipeline("p-cb-iso", new[]
        {
            new CircuitBreakerResiliencePolicy("iso-cb", TimeSpan.FromSeconds(30), 1, 0.5, 1, null, null, breaker, timeProvider: tp)
        }, timeProvider: tp));
        registry.RegisterPipeline("p-timeout", new DefaultResiliencePipeline("p-timeout", new[]
        {
            new TimeoutResiliencePolicy(TimeSpan.FromMilliseconds(20), null, tp)
        }, timeProvider: tp));
        registry.RegisterPipeline("p-rl", new DefaultResiliencePipeline("p-rl", new[] { rlPolicy }, timeProvider: tp));
        registry.RegisterPipeline("p-bh", new DefaultResiliencePipeline("p-bh", new[] { bhPolicy }, timeProvider: tp));
        registry.RegisterPipeline("p-budget", new DefaultResiliencePipeline("p-budget", new[]
        {
            new RetryResiliencePolicy(1, TimeSpan.FromMilliseconds(10), 1.0, false, null, null, retryBudget: budget, timeProvider: tp)
        }, timeProvider: tp));

        var executor = new DefaultResilienceExecutor(registry);

        try
        {
            // Act & Assert - Throwing path maps rejections to typed exceptions
            var cbOpenEx = await Assert.ThrowsAsync<VKCircuitBrokenException>(() => executor.ExecuteAsync("p-cb-open", _ => Task.FromResult("x")));
            cbOpenEx.State.Should().Be(VKCircuitState.Open);

            var cbIsoEx = await Assert.ThrowsAsync<VKCircuitBrokenException>(() => executor.ExecuteAsync("p-cb-iso", _ => Task.FromResult("x")));
            cbIsoEx.State.Should().Be(VKCircuitState.Isolated);

            await Assert.ThrowsAsync<VKTimeoutRejectedException>(async () =>
            {
                var timeoutTask = executor.ExecuteAsync("p-timeout", (Func<CancellationToken, Task<string>>)(async ct =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), tp, ct);
                    return "x";
                }));
                await tp.AdvanceUntilCompletedAsync(timeoutTask);
                await timeoutTask;
            });

            await Assert.ThrowsAsync<VKRateLimitRejectedException>(() => executor.ExecuteAsync("p-rl", _ => Task.FromResult("x")));
            await Assert.ThrowsAsync<VKBulkheadRejectedException>(() => executor.ExecuteAsync("p-bh", _ => Task.FromResult("x")));
            var budgetEx = await Assert.ThrowsAsync<VKResilienceRejectedException>(() =>
                executor.ExecuteAsync<string>("p-budget", (Func<CancellationToken, Task<string>>)(_ => throw new InvalidOperationException("fail"))));
            budgetEx.Error.Should().Be(VKResilienceErrors.RetryBudgetExhausted);

            // Act & Assert - Result path maps rejections to VKResult.Failure
            (await executor.ExecuteResultAsync("p-cb-open", _ => Task.FromResult(VKResult.Success("x")))).FirstError.Should().Be(VKResilienceErrors.CircuitBreakerOpen);
            (await executor.ExecuteResultAsync("p-cb-iso", _ => Task.FromResult(VKResult.Success("x")))).FirstError.Should().Be(VKResilienceErrors.CircuitBreakerIsolated);
            (await executor.ExecuteResultAsync("p-rl", _ => Task.FromResult(VKResult.Success("x")))).FirstError.Code.Should().Be(VKResilienceErrors.RateLimitExceeded.Code);
            (await executor.ExecuteResultAsync("p-bh", _ => Task.FromResult(VKResult.Success("x")))).FirstError.Should().Be(VKResilienceErrors.BulkheadExceeded);

            // Act & Assert - Caller cancellation is rethrown verbatim on both ExecuteAsync and ExecuteResultAsync
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(() => executor.ExecuteAsync("p-rl", _ => Task.FromResult("x"), cts.Token));
            await Assert.ThrowsAsync<OperationCanceledException>(() => executor.ExecuteResultAsync("p-rl", _ => Task.FromResult(VKResult.Success("x")), cts.Token));
        }
        finally
        {
            bhRelease.SetResult();
            await bhHoldTask;
        }
    }

    [Fact]
    public async Task Observability_MeterListener_EmitsExpectedMetricsWithoutPartitionKeyTags()
    {
        // Arrange
        var recordedInstruments = new ConcurrentBag<(string Name, KeyValuePair<string, object?>[] Tags)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == "VK.Blocks.Resilience")
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            }
        };

        listener.SetMeasurementEventCallback<long>((instrument, _, tags, _) =>
            recordedInstruments.Add((instrument.Name, tags.ToArray())));
        listener.SetMeasurementEventCallback<double>((instrument, _, tags, _) =>
            recordedInstruments.Add((instrument.Name, tags.ToArray())));
        listener.Start();

        var tp = new FakeTimeProvider { AutoAdvanceOnTimer = true };
        var breaker = new DefaultCircuitBreaker(new VKCircuitBreakerOptions { ConsecutiveFailureThreshold = 1, MinimumThroughput = 1 }, tp);

        const string secretPartitionKey = "tenant-alpha-123";
        const string connPartitionKey = "conn-beta-456";

        var rlPolicy = new RateLimiterResiliencePolicy("obs-rl", 1, TimeSpan.FromMinutes(1), keySelector: _ => secretPartitionKey, timeProvider: tp);

        var pipeline = new DefaultResiliencePipeline(
            "obs-pipeline",
            new IVKResiliencePolicy[]
            {
                new RetryResiliencePolicy(1, TimeSpan.FromMilliseconds(1), 1.0, false, null, null, timeProvider: tp),
                new CircuitBreakerResiliencePolicy("obs-cb", TimeSpan.FromSeconds(30), 1, 0.5, 1, null, null, breaker, keySelector: _ => connPartitionKey, timeProvider: tp),
                rlPolicy
            },
            timeProvider: tp);

        // Act - Trigger retry, circuit breaker open/rejection, and rate-limiter rejection
        await pipeline.ExecuteAsync<string>(
            (_, _) => Task.FromResult(VKResult.Failure<string>(new VKError("Transient.Err", "fail"))),
            VKResilienceContext.Create("obs-op").WithTenantId(secretPartitionKey).WithConnectionId(connPartitionKey));

        // Second call hits CircuitBreaker Open rejection
        await pipeline.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success("ok")),
            VKResilienceContext.Create("obs-op").WithTenantId(secretPartitionKey).WithConnectionId(connPartitionKey));

        // Third direct limiter exhaustion triggers rate_limiter rejection
        await rlPolicy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("ok")), VKResilienceContext.Create("obs-rl-op"));
        await rlPolicy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("ok")), VKResilienceContext.Create("obs-rl-op"));

        // Assert - All 5 expected instruments emitted
        var names = recordedInstruments.Select(x => x.Name).Distinct().ToHashSet();
        names.Should().Contain(VKResilienceDiagnosticsConstants.PipelineExecutionDuration);
        names.Should().Contain(VKResilienceDiagnosticsConstants.StrategyExecutionCount);
        names.Should().Contain(VKResilienceDiagnosticsConstants.RetryAttemptCount);
        names.Should().Contain(VKResilienceDiagnosticsConstants.RejectionCount);
        names.Should().Contain(VKResilienceDiagnosticsConstants.CircuitBreakerOpenCount);

        // Assert - Partition keys MUST NOT appear in any metric tag key or value (prevents cardinality explosion)
        foreach (var (_, tags) in recordedInstruments)
        {
            tags.Select(t => t.Key).Should().NotContain("key");
            tags.Select(t => t.Value?.ToString()).Should().NotContain(secretPartitionKey);
            tags.Select(t => t.Value?.ToString()).Should().NotContain(connPartitionKey);
        }
    }

    private sealed class MinimalServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}
