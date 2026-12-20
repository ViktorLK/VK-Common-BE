using FluentAssertions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Retry.Internal;
using VK.Blocks.Resilience.UnitTests.Utilities;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Retry;

/// <summary>
/// Unit tests for <see cref="RetryResiliencePolicy"/> and <see cref="DefaultRetryBudget"/>.
/// Follows AP.01, CS.01, CS.03, and DL.01.
/// </summary>
public sealed class RetryResiliencePolicyTests
{
    private readonly FakeTimeProvider _timeProvider = new() { AutoAdvanceOnTimer = true };

    private RetryResiliencePolicy CreatePolicy(
        int maxRetries = 3,
        TimeSpan? initialDelay = null,
        double backoffMultiplier = 2.0,
        bool useJitter = false,
        Func<VKError, bool>? shouldRetry = null,
        Action<int, TimeSpan, VKError, VKResilienceContext>? onRetry = null,
        VKRetryBackoffType? backoffType = null,
        TimeSpan? maxDelay = null,
        Func<int, VKError, TimeSpan?>? delayGenerator = null,
        IVKRetryBudget? retryBudget = null,
        TimeProvider? timeProvider = null,
        bool skipPermanentErrors = true) =>
        new(
            maxRetries: maxRetries,
            initialDelay: initialDelay ?? TimeSpan.FromMilliseconds(10),
            backoffMultiplier: backoffMultiplier,
            useJitter: useJitter,
            shouldRetry: shouldRetry,
            onRetry: onRetry,
            backoffType: backoffType,
            maxDelay: maxDelay,
            delayGenerator: delayGenerator,
            retryBudget: retryBudget,
            timeProvider: timeProvider ?? _timeProvider,
            skipPermanentErrors: skipPermanentErrors);

    [Fact]
    public async Task ExecuteAsync_WhenActionSucceedsFirstTime_ReturnsSuccessImmediately()
    {
        // Arrange
        var policy = CreatePolicy();
        int callCount = 0;

        // Act
        var result = await policy.ExecuteAsync(
            (_, _) =>
            {
                callCount++;
                return Task.FromResult(VKResult.Success("SuccessData"));
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("SuccessData");
        callCount.Should().Be(1);
    }

    [Fact]
    public async Task ExecuteAsync_WhenActionFailsThenSucceeds_RetriesAndReturnsSuccess()
    {
        // Arrange
        var policy = CreatePolicy();
        int callCount = 0;

        // Act
        var result = await policy.ExecuteAsync(
            (_, _) =>
            {
                callCount++;
                if (callCount < 3)
                {
                    return Task.FromResult(VKResult.Failure<string>(new VKError("Transient.Error", "Transient failure")));
                }

                return Task.FromResult(VKResult.Success("SuccessData"));
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("SuccessData");
        callCount.Should().Be(3);
    }

    [Fact]
    public async Task ExecuteAsync_WhenRetriesExhausted_ReturnsFailureResult()
    {
        // Arrange
        var policy = CreatePolicy(maxRetries: 3);
        int callCount = 0;

        // Act
        var result = await policy.ExecuteAsync<string>(
            (_, _) =>
            {
                callCount++;
                return Task.FromResult(VKResult.Failure<string>(new VKError("Persistent.Error", "Never succeeds")));
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("Persistent.Error");
        callCount.Should().Be(4); // initial + 3 retries
    }

    [Fact]
    public async Task ExecuteAsync_WhenShouldRetryReturnsFalse_StopsRetryingImmediately()
    {
        // Arrange
        var policy = CreatePolicy(shouldRetry: error => error.Code != "Fatal.Error");
        int callCount = 0;

        // Act
        var result = await policy.ExecuteAsync<string>(
            (_, _) =>
            {
                callCount++;
                return Task.FromResult(VKResult.Failure<string>(new VKError("Fatal.Error", "Do not retry")));
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        callCount.Should().Be(1);
    }

    [Fact]
    public async Task ExecuteAsync_WhenPermanentErrorAndSkipPermanentErrorsEnabled_DoesNotRetry()
    {
        // Arrange
        var policy = CreatePolicy(maxRetries: 3, skipPermanentErrors: true);
        int callCount = 0;

        // Act
        var result = await policy.ExecuteAsync<string>(
            (_, _) =>
            {
                callCount++;
                return Task.FromResult(VKResult.Failure<string>(new VKError("Validation.Invalid", "Bad input", VKErrorType.Validation)));
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        callCount.Should().Be(1);
    }

    [Fact]
    public async Task ExecuteAsync_InvokesOnRetryCallbackWithAttemptAndDelay()
    {
        // Arrange
        int retryCallbackCount = 0;
        int callCount = 0;
        var policy = CreatePolicy(
            onRetry: (attempt, _, error, _) =>
            {
                retryCallbackCount++;
                attempt.Should().Be(retryCallbackCount);
                error.Code.Should().Be("Temp.Error");
            });

        // Act
        var result = await policy.ExecuteAsync(
            (_, _) =>
            {
                callCount++;
                if (callCount < 3)
                {
                    return Task.FromResult(VKResult.Failure(new VKError("Temp.Error", "Retry needed")));
                }

                return Task.FromResult(VKResult.Success());
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        retryCallbackCount.Should().Be(2);
    }

    [Fact]
    public async Task ExecuteAsync_WhenActionThrowsException_CatchesAndRetries()
    {
        // Arrange
        var policy = CreatePolicy();
        int callCount = 0;

        // Act
        var result = await policy.ExecuteAsync<string>(
            (_, _) =>
            {
                callCount++;
                if (callCount < 2)
                {
                    throw new InvalidOperationException("Temporary network blip");
                }

                return Task.FromResult(VKResult.Success("Recovered"));
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("Recovered");
        callCount.Should().Be(2);
    }

    [Fact]
    public async Task ExecuteAsync_WhenActionAlwaysThrows_ReturnsRetryExhaustedFailure()
    {
        // Arrange
        var policy = CreatePolicy(maxRetries: 3);
        int callCount = 0;

        // Act
        var result = await policy.ExecuteAsync<int>(
            (_, _) =>
            {
                callCount++;
                throw new InvalidOperationException("Fatal database error");
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("Resilience.RetryExhausted");
        callCount.Should().Be(4);
    }

    [Theory]
    [InlineData(VKRetryBackoffType.Constant, new double[] { 100, 100, 100 })]
    [InlineData(VKRetryBackoffType.Linear, new double[] { 100, 200, 300 })]
    [InlineData(VKRetryBackoffType.Exponential, new double[] { 100, 200, 400 })]
    public async Task ExecuteAsync_BackoffModesWithoutJitter_ProduceExpectedDelaySequences(
        VKRetryBackoffType backoffType,
        double[] expectedDelaysMs)
    {
        // Arrange
        var recordedDelaysMs = new List<double>();
        var policy = CreatePolicy(
            maxRetries: 3,
            initialDelay: TimeSpan.FromMilliseconds(100),
            backoffMultiplier: 2.0,
            useJitter: false,
            backoffType: backoffType,
            maxDelay: TimeSpan.FromSeconds(30),
            onRetry: (_, delay, _, _) => recordedDelaysMs.Add(delay.TotalMilliseconds));

        // Act
        var result = await policy.ExecuteAsync<string>(
            (_, _) => Task.FromResult(VKResult.Failure<string>(new VKError("Transient.Err", "fail"))),
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        recordedDelaysMs.Should().Equal(expectedDelaysMs);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCalculatedOrRetryAfterDelayExceedsMaxDelay_CapsAtMaxDelay()
    {
        // Arrange
        var recordedDelaysMs = new List<double>();
        var metadata = new Dictionary<string, object> { ["RetryAfter"] = TimeSpan.FromSeconds(10) };
        var policy = CreatePolicy(
            maxRetries: 3,
            initialDelay: TimeSpan.FromMilliseconds(100),
            backoffMultiplier: 4.0,
            useJitter: false,
            backoffType: VKRetryBackoffType.Exponential,
            maxDelay: TimeSpan.FromMilliseconds(250),
            onRetry: (_, delay, _, _) => recordedDelaysMs.Add(delay.TotalMilliseconds));

        // Act
        await policy.ExecuteAsync<string>(
            (_, _) => Task.FromResult(VKResult.Failure<string>(new VKError("Rate.Limited", "429", VKErrorType.TooManyRequests, metadata))),
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        recordedDelaysMs.Should().Equal(250d, 250d, 250d);
    }

    [Fact]
    public async Task ExecuteAsync_WhenContextRetryAfterIsSet_OverridesBackoffOnce()
    {
        // Arrange
        var recordedDelays = new List<TimeSpan>();
        var policy = CreatePolicy(
            maxRetries: 2,
            initialDelay: TimeSpan.FromMilliseconds(100),
            backoffMultiplier: 2.0,
            useJitter: false,
            backoffType: VKRetryBackoffType.Exponential,
            maxDelay: TimeSpan.FromSeconds(10),
            onRetry: (_, delay, _, _) => recordedDelays.Add(delay));

        var ctx = VKResilienceContext.Create("op");
        ctx.RetryAfter = TimeSpan.FromMilliseconds(750);

        // Act
        await policy.ExecuteAsync<string>(
            (_, _) => Task.FromResult(VKResult.Failure<string>(new VKError("Transient.Fail", "fail"))),
            ctx,
            CancellationToken.None);

        // Assert - Attempt 1 uses RetryAfter (750ms); attempt 2 falls back to Exponential (100 * 2^1 = 200ms)
        recordedDelays.Should().Equal(TimeSpan.FromMilliseconds(750), TimeSpan.FromMilliseconds(200));
    }

    [Fact]
    public async Task ExecuteAsync_WhenRetryBudgetExhausted_StopsAndRecoversAfterWindow()
    {
        // Arrange - Allow 1 retry permit per second (ratio 0.1 * 1 req = 0, MinRetriesPerSecond = 1)
        var tp = new FakeTimeProvider { AutoAdvanceOnTimer = true };
        var budget = new DefaultRetryBudget(
            new VKRetryOptions { RetryBudgetRatio = 0.1, MinRetriesPerSecond = 1 },
            tp);
        var policy = CreatePolicy(
            maxRetries: 3,
            initialDelay: TimeSpan.FromMilliseconds(10),
            backoffType: VKRetryBackoffType.Constant,
            useJitter: false,
            retryBudget: budget,
            timeProvider: tp);

        // Act - Request 1 uses the single permit on retry #1 and exhausts on retry #2
        var firstResult = await policy.ExecuteAsync<string>(
            (_, _) => Task.FromResult(VKResult.Failure<string>(new VKError("Transient.Err", "fail"))),
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        firstResult.IsFailure.Should().BeTrue();
        firstResult.FirstError.Should().Be(VKResilienceErrors.RetryBudgetExhausted);

        // Act - Advance past 1s sliding window so old retry permit is evicted
        tp.Advance(TimeSpan.FromSeconds(2));
        int attempt = 0;
        var recoveredResult = await policy.ExecuteAsync(
            (_, _) =>
            {
                attempt++;
                return Task.FromResult(attempt == 2
                    ? VKResult.Success("ok")
                    : VKResult.Failure<string>(new VKError("Transient.Err", "fail")));
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        recoveredResult.IsSuccess.Should().BeTrue();
        recoveredResult.Value.Should().Be("ok");
    }

    [Fact]
    public async Task ExecuteAsync_WhenNotIdempotent_ExecutesOnceWithoutRetrying()
    {
        // Arrange
        var policy = CreatePolicy(maxRetries: 3);
        int calls = 0;
        var nonIdempotentContext = VKResilienceContext.Create("charge-card").WithIdempotent(false);

        // Act
        var result = await policy.ExecuteAsync<string>(
            (_, _) =>
            {
                calls++;
                return Task.FromResult(VKResult.Failure<string>(new VKError("Transient.Err", "fail")));
            },
            nonIdempotentContext,
            CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        calls.Should().Be(1);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCancelled_ThrowsOperationCanceledExceptionWithoutRetrying()
    {
        // Arrange
        var policy = CreatePolicy(maxRetries: 3);
        using var cts = new CancellationTokenSource();
        int calls = 0;

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await policy.ExecuteAsync<string>(
                (_, ct) =>
                {
                    calls++;
                    cts.Cancel();
                    ct.ThrowIfCancellationRequested();
                    return Task.FromResult(VKResult.Success("unreachable"));
                },
                VKResilienceContext.Create("op"),
                cts.Token);
        });

        calls.Should().Be(1);
    }

    [Fact]
    public async Task ExecuteAsync_WithCustomDelayGenerator_UsesGeneratedDelays()
    {
        // Arrange
        var recordedDelaysMs = new List<double>();
        var policy = CreatePolicy(
            maxRetries: 2,
            initialDelay: TimeSpan.FromMilliseconds(10),
            backoffType: VKRetryBackoffType.Constant,
            delayGenerator: (attempt, _) => TimeSpan.FromMilliseconds(attempt * 50),
            onRetry: (_, delay, _, _) => recordedDelaysMs.Add(delay.TotalMilliseconds));

        // Act
        var result = await policy.ExecuteAsync<string>(
            (_, _) => Task.FromResult(VKResult.Failure<string>(new VKError("Transient.Err", "fail"))),
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        recordedDelaysMs.Should().Equal(50d, 100d);
    }

    [Fact]
    public async Task ExecuteAsync_WhenMaxRetriesIsZero_ExecutesOnceWithoutRetrying()
    {
        // Arrange
        var policy = CreatePolicy(maxRetries: 0);
        int calls = 0;

        // Act
        var result = await policy.ExecuteAsync<string>(
            (_, _) =>
            {
                calls++;
                return Task.FromResult(VKResult.Failure<string>(new VKError("Err", "fail")));
            },
            VKResilienceContext.Create("op"),
            CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        calls.Should().Be(1);
    }
}
