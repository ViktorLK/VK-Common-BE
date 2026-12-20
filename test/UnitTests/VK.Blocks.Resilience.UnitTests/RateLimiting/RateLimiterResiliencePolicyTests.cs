using FluentAssertions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.RateLimiting.Internal;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.RateLimiting;

/// <summary>
/// Unit tests for <see cref="RateLimiterResiliencePolicy"/>.
/// Follows AP.01, CS.01, and DL.01.
/// </summary>
public sealed class RateLimiterResiliencePolicyTests
{
    [Fact]
    public async Task ExecuteAsync_UnderPermitLimit_ReturnsSuccess()
    {
        // Arrange
        var policy = new RateLimiterResiliencePolicy(
            key: "tenant-1",
            permitLimit: 5,
            window: TimeSpan.FromMinutes(1));

        // Act
        var r1 = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("1")), VKResilienceContext.Create("op"), CancellationToken.None);
        var r2 = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("2")), VKResilienceContext.Create("op"), CancellationToken.None);

        // Assert
        r1.IsSuccess.Should().BeTrue();
        r2.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_ExceedsPermitLimit_ReturnsRateLimitExceeded()
    {
        // Arrange
        var policy = new RateLimiterResiliencePolicy(
            key: "tenant-2",
            permitLimit: 3,
            window: TimeSpan.FromMinutes(1));

        for (int i = 0; i < 3; i++)
        {
            var ok = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success(i)), VKResilienceContext.Create("op"), CancellationToken.None);
            ok.IsSuccess.Should().BeTrue();
        }

        // Act
        var rejected = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success(4)), VKResilienceContext.Create("op"), CancellationToken.None);

        // Assert
        rejected.IsFailure.Should().BeTrue();
        rejected.FirstError.Code.Should().Be("Resilience.RateLimitExceeded");
    }

    [Fact]
    public async Task ExecuteAsync_WhenTimeWindowExpires_AllowsSubsequentRequests()
    {
        // Arrange
        var policy = new RateLimiterResiliencePolicy(
            key: "tenant-3",
            permitLimit: 2,
            window: TimeSpan.FromMilliseconds(120));

        (await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success(1)), VKResilienceContext.Create("op"), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success(2)), VKResilienceContext.Create("op"), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success(3)), VKResilienceContext.Create("op"), CancellationToken.None)).IsFailure.Should().BeTrue();

        // Act - Wait for sliding window to replenish
        VKResult<int> afterWindow = VKResult.Failure<int>(VKResilienceErrors.RateLimitExceeded);
        for (int i = 0; i < 20; i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50));
            afterWindow = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success(4)), VKResilienceContext.Create("op"), CancellationToken.None);
            if (afterWindow.IsSuccess)
            {
                break;
            }
        }

        // Assert
        afterWindow.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_WithKeySelector_IsolatesPartitions()
    {
        // Arrange
        var policy = new RateLimiterResiliencePolicy(
            key: "default",
            permitLimit: 1,
            window: TimeSpan.FromMinutes(1),
            keySelector: ctx => ctx.OperationKey);

        // Act
        var a1 = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("a1")), VKResilienceContext.Create("tenant-a"), CancellationToken.None);
        var a2 = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("a2")), VKResilienceContext.Create("tenant-a"), CancellationToken.None);
        var b1 = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("b1")), VKResilienceContext.Create("tenant-b"), CancellationToken.None);

        // Assert
        a1.IsSuccess.Should().BeTrue();
        a2.IsFailure.Should().BeTrue();
        a2.FirstError.Code.Should().Be("Resilience.RateLimitExceeded");
        b1.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_UnderHighConcurrency_NeverExceedsPermitLimit()
    {
        // Arrange - 200 concurrent callers competing for 25 permits
        const int totalTasks = 200;
        const int permitLimit = 25;
        var policy = new RateLimiterResiliencePolicy(
            key: "shared-tenant-stress",
            permitLimit: permitLimit,
            window: TimeSpan.FromMinutes(1));

        using var startGate = new ManualResetEventSlim(false);
        int acquiredCount = 0;

        var tasks = Enumerable.Range(0, totalTasks).Select(_ => Task.Run(async () =>
        {
            startGate.Wait();
            var res = await policy.ExecuteAsync(
                (_, _) => Task.FromResult(VKResult.Success("ok")),
                VKResilienceContext.Create("stress-op"),
                CancellationToken.None);
            if (res.IsSuccess)
            {
                Interlocked.Increment(ref acquiredCount);
            }
        })).ToArray();

        // Act
        startGate.Set();
        await Task.WhenAll(tasks);

        // Assert
        acquiredCount.Should().Be(permitLimit);
    }

    [Fact]
    public void Constructor_WhenKeyIsNullOrWhitespace_ThrowsArgumentException()
    {
        var act = () => new RateLimiterResiliencePolicy("  ", permitLimit: 5, window: TimeSpan.FromSeconds(10));
        act.Should().Throw<ArgumentException>();
    }
}
