using FluentAssertions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.RateLimiting.Internal;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Common;

public sealed class TokenBucketResiliencePolicyTests
{
    [Fact]
    public void Metadata_IsPopulated()
    {
        var policy = new TokenBucketResiliencePolicy("api-key", tokensPerSecond: 10, maxBurstTokens: 20, tokens: 2.0, order: 450);

        policy.Metadata.StrategyName.Should().Be("TokenBucket");
        policy.Metadata.Key.Should().Be("api-key");
        policy.Metadata.Order.Should().Be(450);
    }

    [Fact]
    public async Task ExecuteAsync_WhenTokenAcquired_ExecutesAction()
    {
        var policy = new TokenBucketResiliencePolicy("api-key", tokensPerSecond: 10, maxBurstTokens: 5, tokens: 1.0);
        var result = await policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success("ok")),
            new VKResilienceContext { OperationKey = "op" });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("ok");
    }

    [Fact]
    public async Task ExecuteAsync_WhenBurstExhausted_ReturnsFailureWithoutCallingAction()
    {
        var policy = new TokenBucketResiliencePolicy("api-key", tokensPerSecond: 1, maxBurstTokens: 1, tokens: 1.0);

        var first = await policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success("first")),
            new VKResilienceContext { OperationKey = "op" });
        first.IsSuccess.Should().BeTrue();

        bool actionCalled = false;
        var second = await policy.ExecuteAsync<string>((_, _) =>
        {
            actionCalled = true;
            return Task.FromResult(VKResult.Success("second"));
        }, new VKResilienceContext { OperationKey = "op" });

        actionCalled.Should().BeFalse();
        second.IsFailure.Should().BeTrue();
        second.FirstError.Code.Should().Be("Resilience.RateLimitExceeded");
    }

    [Fact]
    public async Task ExecuteAsync_WithKeySelector_IsolatesSelectedKeys()
    {
        var policy = new TokenBucketResiliencePolicy(
            "default-key",
            tokensPerSecond: 1,
            maxBurstTokens: 1,
            tokens: 1.0,
            keySelector: ctx => ctx.OperationKey);

        var r1 = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success()), new VKResilienceContext { OperationKey = "key-a" });
        var r2 = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success()), new VKResilienceContext { OperationKey = "key-a" });
        var r3 = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success()), new VKResilienceContext { OperationKey = "key-b" });

        r1.IsSuccess.Should().BeTrue();
        r2.IsFailure.Should().BeTrue();
        r3.IsSuccess.Should().BeTrue();
    }
}
