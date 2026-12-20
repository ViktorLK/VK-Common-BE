using FluentAssertions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common.Internal;
using VK.Blocks.Resilience.Retry.Internal;
using VK.Blocks.Resilience.Timeout.Internal;
using VK.Blocks.Resilience.UnitTests.Utilities;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Timeout;

/// <summary>
/// Unit tests for <see cref="TimeoutResiliencePolicy"/> and nested Total/Attempt timeout composition.
/// Follows AP.01, CS.01, CS.03, and DL.01.
/// </summary>
public sealed class TimeoutResiliencePolicyTests
{
    private readonly FakeTimeProvider _timeProvider = new();

    [Fact]
    public async Task ExecuteAsync_WhenActionCompletesWithinTimeout_ReturnsSuccess()
    {
        // Arrange
        var policy = new TimeoutResiliencePolicy(TimeSpan.FromSeconds(5), timeProvider: _timeProvider);

        // Act
        var result = await policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success("CompletedInTime")),
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("CompletedInTime");
    }

    [Fact]
    public async Task ExecuteAsync_WhenTimeoutExpires_ReturnsTimeoutFailure()
    {
        // Arrange
        var policy = new TimeoutResiliencePolicy(TimeSpan.FromMilliseconds(50), timeProvider: _timeProvider);

        // Act - Uses FakeTimeProvider, zero real delay
        var executionTask = policy.ExecuteAsync(
            async (_, ct) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(2), _timeProvider, ct);
                return VKResult.Success("ShouldNotReach");
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        await _timeProvider.AdvanceUntilCompletedAsync(executionTask);
        var result = await executionTask;

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("Resilience.Timeout");
    }

    [Fact]
    public async Task ExecuteAsync_WhenTimeoutExpires_InvokesOnTimeoutCallback()
    {
        // Arrange
        bool callbackInvoked = false;
        var policy = new TimeoutResiliencePolicy(
            TimeSpan.FromMilliseconds(50),
            onTimeout: (span, _) =>
            {
                callbackInvoked = true;
                span.TotalMilliseconds.Should().Be(50);
            },
            timeProvider: _timeProvider);

        // Act
        var executionTask = policy.ExecuteAsync(
            async (_, ct) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(2), _timeProvider, ct);
                return VKResult.Success("Unreachable");
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        await _timeProvider.AdvanceUntilCompletedAsync(executionTask);
        var result = await executionTask;

        // Assert
        result.IsFailure.Should().BeTrue();
        callbackInvoked.Should().BeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_WhenCallerCancelled_RethrowsWithoutInvokingOnTimeout()
    {
        // Arrange
        bool onTimeoutInvoked = false;
        using var callerCts = new CancellationTokenSource();
        var policy = new TimeoutResiliencePolicy(
            TimeSpan.FromSeconds(1),
            onTimeout: (_, _) => onTimeoutInvoked = true,
            timeProvider: _timeProvider);

        // Act & Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await policy.ExecuteAsync(
                async (_, ct) =>
                {
                    callerCts.Cancel();
                    await Task.Delay(TimeSpan.FromSeconds(5), _timeProvider, ct);
                    return VKResult.Success("unreachable");
                },
                VKResilienceContext.Create("op"),
                callerCts.Token);
        });

        onTimeoutInvoked.Should().BeFalse();
    }

    [Fact]
    public async Task NestedTotalAndAttemptTimeout_WhenRetryRecoversWithinTotalTimeout_ReturnsSuccess()
    {
        // Arrange - TotalTimeout(1000ms) -> Retry(2x, 50ms) -> AttemptTimeout(200ms)
        var tp = new FakeTimeProvider();
        var timedOutEvents = new List<string>();
        var pipeline = new DefaultResiliencePipeline(
            "nested-recover",
            new IVKResiliencePolicy[]
            {
                new TimeoutResiliencePolicy(TimeSpan.FromMilliseconds(1000), (_, _) => timedOutEvents.Add("Total"), tp, order: 50, strategyName: "TotalTimeout"),
                new RetryResiliencePolicy(2, TimeSpan.FromMilliseconds(50), 1.0, false, null, null, order: 200, backoffType: VKRetryBackoffType.Constant, timeProvider: tp),
                new TimeoutResiliencePolicy(TimeSpan.FromMilliseconds(200), (_, _) => timedOutEvents.Add("Attempt"), tp, order: 350, strategyName: "AttemptTimeout")
            },
            timeProvider: tp);

        int attempt = 0;

        // Act - Attempt 1 exceeds AttemptTimeout(200ms); Attempt 2 completes immediately
        var executionTask = pipeline.ExecuteAsync<string>(
            async (_, ct) =>
            {
                attempt++;
                if (attempt == 1)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(400), tp, ct);
                }

                return VKResult.Success("RecoveredOnAttempt2");
            },
            VKResilienceContext.Create("nested-op"));

        await tp.AdvanceUntilCompletedAsync(executionTask);
        var result = await executionTask;

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("RecoveredOnAttempt2");
        attempt.Should().Be(2);
        timedOutEvents.Should().Equal("Attempt");
    }

    [Fact]
    public async Task NestedTotalAndAttemptTimeout_WhenTotalTimeoutExpiresDuringRetries_AbortsWithTotalTimeout()
    {
        // Arrange - TotalTimeout(350ms) wraps Retry(3x, 100ms) wrapping AttemptTimeout(200ms)
        var tp = new FakeTimeProvider();
        var timedOutEvents = new List<string>();
        var pipeline = new DefaultResiliencePipeline(
            "nested-total-abort",
            new IVKResiliencePolicy[]
            {
                new TimeoutResiliencePolicy(TimeSpan.FromMilliseconds(350), (_, _) => timedOutEvents.Add("Total"), tp, order: 50, strategyName: "TotalTimeout"),
                new RetryResiliencePolicy(3, TimeSpan.FromMilliseconds(100), 1.0, false, null, null, order: 200, backoffType: VKRetryBackoffType.Constant, timeProvider: tp),
                new TimeoutResiliencePolicy(TimeSpan.FromMilliseconds(200), (_, _) => timedOutEvents.Add("Attempt"), tp, order: 350, strategyName: "AttemptTimeout")
            },
            timeProvider: tp);

        int attempts = 0;
        var attempt1Started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempt2Started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act - Attempt 1 times out at 200ms -> 100ms retry delay (t=300ms) -> Attempt 2 cut short by TotalTimeout at 350ms
        var executionTask = pipeline.ExecuteAsync<string>(
            async (_, ct) =>
            {
                int current = Interlocked.Increment(ref attempts);
                if (current == 1) attempt1Started.TrySetResult();
                if (current == 2) attempt2Started.TrySetResult();
                await Task.Delay(TimeSpan.FromMilliseconds(500), tp, ct);
                return VKResult.Success("Unreachable");
            },
            VKResilienceContext.Create("nested-abort-op"));

        await attempt1Started.Task;
        tp.Advance(TimeSpan.FromMilliseconds(200)); // Attempt 1 times out -> Retry schedules 100ms delay
        await Task.Delay(20);
        tp.Advance(TimeSpan.FromMilliseconds(100)); // Retry delay expires -> Attempt 2 starts
        await attempt2Started.Task;
        tp.Advance(TimeSpan.FromMilliseconds(50));  // TotalTimeout fires at 350ms
        var result = await executionTask;

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("Resilience.Timeout");
        attempts.Should().Be(2);
        timedOutEvents.Should().Equal("Attempt", "Total");
    }

    [Fact]
    public async Task ExecuteAsync_NonGenericVKResult_WhenCompletes_ReturnsSuccess()
    {
        // Arrange
        var policy = new TimeoutResiliencePolicy(TimeSpan.FromSeconds(2), timeProvider: _timeProvider);

        // Act
        var result = await policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success()),
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_NonGenericVKResult_WhenTimesOut_ReturnsTimeoutFailure()
    {
        // Arrange
        var policy = new TimeoutResiliencePolicy(TimeSpan.FromMilliseconds(50), timeProvider: _timeProvider);

        // Act
        var executionTask = policy.ExecuteAsync(
            async (_, ct) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(2), _timeProvider, ct);
                return VKResult.Success();
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        await _timeProvider.AdvanceUntilCompletedAsync(executionTask);
        var result = await executionTask;

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("Resilience.Timeout");
    }

    [Fact]
    public async Task ExecuteAsync_WhenTimeoutIsZeroOrNegative_ReturnsTimeoutImmediately()
    {
        // Arrange
        bool actionInvoked = false;
        bool onTimeoutInvoked = false;
        var policy = new TimeoutResiliencePolicy(
            TimeSpan.Zero,
            onTimeout: (_, _) => onTimeoutInvoked = true,
            timeProvider: _timeProvider);

        // Act
        var result = await policy.ExecuteAsync(
            (_, _) =>
            {
                actionInvoked = true;
                return Task.FromResult(VKResult.Success("ok"));
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("Resilience.Timeout");
        actionInvoked.Should().BeFalse();
        onTimeoutInvoked.Should().BeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_WhenActionThrowsException_ReturnsExecutionFailed()
    {
        // Arrange
        var policy = new TimeoutResiliencePolicy(TimeSpan.FromSeconds(1), timeProvider: _timeProvider);

        // Act
        var result = await policy.ExecuteAsync<string>(
            (_, _) => throw new InvalidOperationException("boom"),
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("Resilience.ExecutionFailed");
        result.FirstError.Description.Should().Contain("boom");
    }
}
