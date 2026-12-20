using FluentAssertions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Bulkhead.Internal;
using VK.Blocks.Resilience.UnitTests.Utilities;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Bulkhead;

/// <summary>
/// Unit tests for <see cref="BulkheadResiliencePolicy"/>.
/// Follows AP.01, CS.01, CS.03, and DL.01.
/// </summary>
public sealed class BulkheadResiliencePolicyTests
{
    private readonly FakeTimeProvider _timeProvider = new();

    [Fact]
    public async Task ExecuteAsync_UnderConcurrencyLimit_ReturnsSuccess()
    {
        // Arrange
        var policy = new BulkheadResiliencePolicy(
            key: "pool-1",
            maxParallelization: 2,
            maxQueuedCount: 0,
            queueTimeout: null,
            timeProvider: _timeProvider);

        // Act
        var result = await policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success("ok")),
            VKResilienceContext.Create("op-1"),
            CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("ok");
    }

    [Fact]
    public async Task ExecuteAsync_WhenAtCapacityAndQueuingDisabled_ReturnsBulkheadExceededFailure()
    {
        // Arrange - MaxParallelization = 1, MaxQueuedCount = 0
        var policy = new BulkheadResiliencePolicy(
            key: "pool-reject",
            maxParallelization: 1,
            maxQueuedCount: 0,
            queueTimeout: null,
            timeProvider: _timeProvider);

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstTask = policy.ExecuteAsync(
            async (_, _) =>
            {
                entered.SetResult();
                await release.Task;
                return VKResult.Success("first");
            },
            VKResilienceContext.Create("op-first"),
            CancellationToken.None);

        await entered.Task;

        // Act - Second execution should immediately fail without queuing
        var secondResult = await policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success("second")),
            VKResilienceContext.Create("op-second"),
            CancellationToken.None);

        release.SetResult();
        var firstResult = await firstTask;

        // Assert
        firstResult.IsSuccess.Should().BeTrue();
        secondResult.IsFailure.Should().BeTrue();
        secondResult.FirstError.Code.Should().Be("Resilience.BulkheadExceeded");
    }

    [Fact]
    public async Task ExecuteAsync_WhenQueuedAndSlotReleasedInTime_AcquiresSlotAndSucceeds()
    {
        // Arrange
        var policy = new BulkheadResiliencePolicy(
            key: "queue-pool",
            maxParallelization: 1,
            maxQueuedCount: 1,
            queueTimeout: TimeSpan.FromSeconds(5),
            timeProvider: _timeProvider);

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstTask = policy.ExecuteAsync(
            async (_, _) =>
            {
                entered.SetResult();
                await release.Task;
                return VKResult.Success("first");
            },
            VKResilienceContext.Create("op-1"),
            CancellationToken.None);

        await entered.Task;

        // Act - Second request enters queue, then first releases slot
        var secondTask = policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success("second")),
            VKResilienceContext.Create("op-2"),
            CancellationToken.None);

        release.SetResult();

        var firstResult = await firstTask;
        var secondResult = await secondTask;

        // Assert
        firstResult.IsSuccess.Should().BeTrue();
        secondResult.IsSuccess.Should().BeTrue();
        secondResult.Value.Should().Be("second");
    }

    [Fact]
    public async Task ExecuteAsync_WhenQueueTimeoutExpires_ReturnsBulkheadExceeded()
    {
        // Arrange
        var policy = new BulkheadResiliencePolicy(
            key: "queue-timeout-pool",
            maxParallelization: 1,
            maxQueuedCount: 1,
            queueTimeout: TimeSpan.FromMilliseconds(50),
            timeProvider: _timeProvider);

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstTask = policy.ExecuteAsync(
            async (_, _) =>
            {
                entered.SetResult();
                await release.Task;
                return VKResult.Success("first");
            },
            VKResilienceContext.Create("op-1"),
            CancellationToken.None);

        await entered.Task;

        // Act - Second request queues and times out deterministically via FakeTimeProvider
        var queuedTask = policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success("second")),
            VKResilienceContext.Create("op-2"),
            CancellationToken.None);

        await _timeProvider.AdvanceUntilCompletedAsync(queuedTask);
        var queuedResult = await queuedTask;

        release.SetResult();
        await firstTask;

        // Assert
        queuedResult.IsFailure.Should().BeTrue();
        queuedResult.FirstError.Code.Should().Be("Resilience.BulkheadExceeded");
    }

    [Fact]
    public async Task ExecuteAsync_WhenQueuedAndCallerCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var policy = new BulkheadResiliencePolicy(
            key: "queue-cancel-pool",
            maxParallelization: 1,
            maxQueuedCount: 1,
            queueTimeout: TimeSpan.FromSeconds(5),
            timeProvider: _timeProvider);

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstTask = policy.ExecuteAsync(
            async (_, _) =>
            {
                entered.SetResult();
                await release.Task;
                return VKResult.Success("first");
            },
            VKResilienceContext.Create("op-1"),
            CancellationToken.None);

        await entered.Task;

        using var cts = new CancellationTokenSource();
        var queuedTask = policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success("second")),
            VKResilienceContext.Create("op-2"),
            cts.Token);

        // Act
        cts.Cancel();

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queuedTask);

        release.SetResult();
        await firstTask;
    }

    [Fact]
    public async Task ExecuteAsync_WhenKeySelectorUsed_PartitionsConcurrencyByKey()
    {
        // Arrange
        var policy = new BulkheadResiliencePolicy(
            key: "default-pool",
            maxParallelization: 1,
            maxQueuedCount: 0,
            queueTimeout: null,
            keySelector: ctx => ctx.OperationKey,
            timeProvider: _timeProvider);

        var enteredA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var taskA = policy.ExecuteAsync(
            async (_, _) =>
            {
                enteredA.SetResult();
                await releaseA.Task;
                return VKResult.Success("A");
            },
            VKResilienceContext.Create("tenant-a"),
            CancellationToken.None);

        await enteredA.Task;

        // Act - Different key succeeds while tenant-a is full
        var resultB = await policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success("B")),
            VKResilienceContext.Create("tenant-b"),
            CancellationToken.None);

        var rejectedA = await policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success("A2")),
            VKResilienceContext.Create("tenant-a"),
            CancellationToken.None);

        releaseA.SetResult();
        await taskA;

        // Assert
        resultB.IsSuccess.Should().BeTrue();
        rejectedA.IsFailure.Should().BeTrue();
        rejectedA.FirstError.Code.Should().Be("Resilience.BulkheadExceeded");
    }

    [Fact]
    public async Task ExecuteAsync_UnderHighConcurrencyStress_NeverExceedsMaxParallelization()
    {
        // Arrange - 250 concurrent tasks competing for maxParallelization=8, maxQueuedCount=24
        const int totalTasks = 250;
        const int maxParallelization = 8;
        const int maxQueuedCount = 24;

        var policy = new BulkheadResiliencePolicy(
            key: "stress-pool",
            maxParallelization: maxParallelization,
            maxQueuedCount: maxQueuedCount,
            queueTimeout: TimeSpan.FromSeconds(10),
            timeProvider: TimeProvider.System);

        using var startGate = new ManualResetEventSlim(false);
        int currentConcurrency = 0;
        int peakConcurrency = 0;
        int succeededCount = 0;
        int rejectedCount = 0;

        var tasks = Enumerable.Range(0, totalTasks).Select(_ => Task.Run(async () =>
        {
            startGate.Wait();
            var res = await policy.ExecuteAsync(
                async (_, _) =>
                {
                    int active = Interlocked.Increment(ref currentConcurrency);
                    int snapshotPeak;
                    do
                    {
                        snapshotPeak = Volatile.Read(ref peakConcurrency);
                        if (active <= snapshotPeak)
                        {
                            break;
                        }
                    }
                    while (Interlocked.CompareExchange(ref peakConcurrency, active, snapshotPeak) != snapshotPeak);

                    await Task.Yield();
                    Interlocked.Decrement(ref currentConcurrency);
                    return VKResult.Success("ok");
                },
                VKResilienceContext.Create("stress-op"),
                CancellationToken.None);

            if (res.IsSuccess)
            {
                Interlocked.Increment(ref succeededCount);
            }
            else
            {
                res.FirstError.Code.Should().Be("Resilience.BulkheadExceeded");
                Interlocked.Increment(ref rejectedCount);
            }
        })).ToArray();

        // Act
        startGate.Set();
        await Task.WhenAll(tasks);

        // Assert
        peakConcurrency.Should().BeLessThanOrEqualTo(maxParallelization);
        peakConcurrency.Should().BeGreaterThan(0);
        (succeededCount + rejectedCount).Should().Be(totalTasks);
    }

    [Fact]
    public void Constructor_WhenKeyIsNullOrWhitespace_ThrowsArgumentException()
    {
        // Act & Assert
        var act = () => new BulkheadResiliencePolicy("   ", maxParallelization: 1, maxQueuedCount: 0, queueTimeout: null);
        act.Should().Throw<ArgumentException>();
    }
}
