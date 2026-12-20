using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common;
using VK.Blocks.Resilience.Fallback.Internal;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Common;

public sealed class FallbackResiliencePolicyTests
{
    private static VKResilienceContext CreateContext() => new() { OperationKey = "fallback-op" };

    [Fact]
    public void Metadata_IsPopulated()
    {
        var policy = new FallbackResiliencePolicy(
            (_, _, _) => Task.FromResult<object?>(VKResult.Success("fb")),
            null,
            order: 10);

        policy.Metadata.StrategyName.Should().Be("Fallback");
        policy.Metadata.Order.Should().Be(10);
    }

    [Fact]
    public async Task ExecuteAsync_WhenPrimarySucceeds_ReturnsPrimaryWithoutFallback()
    {
        bool fallbackCalled = false;
        var policy = new FallbackResiliencePolicy(
            (_, _, _) =>
            {
                fallbackCalled = true;
                return Task.FromResult<object?>(VKResult.Success("fb"));
            },
            null);

        var result = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("primary")), CreateContext());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("primary");
        fallbackCalled.Should().BeFalse();
    }

    [Fact]
    public async Task ExecuteAsync_WhenPrimaryFails_InvokesFallbackAndCallbacks()
    {
        bool onFallbackCalled = false;
        var policy = new FallbackResiliencePolicy(
            (err, _, _) => Task.FromResult<object?>(VKResult.Success($"recovered:{err.Code}")),
            null,
            onFallback: (_, _) => onFallbackCalled = true,
            logger: NullLogger.Instance);

        var result = await policy.ExecuteAsync<string>(
            (_, _) => Task.FromResult(VKResult.Failure<string>(new VKError("Primary.Err", "fail"))),
            CreateContext());

        onFallbackCalled.Should().BeTrue();
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("recovered:Primary.Err");
    }

    [Fact]
    public async Task ExecuteAsync_WhenShouldHandleReturnsFalse_SkipsFallback()
    {
        bool fallbackCalled = false;
        var policy = new FallbackResiliencePolicy(
            (_, _, _) =>
            {
                fallbackCalled = true;
                return Task.FromResult<object?>(VKResult.Success("fb"));
            },
            null,
            shouldHandle: err => err.Code != "Skip.Me");

        var result = await policy.ExecuteAsync<string>(
            (_, _) => Task.FromResult(VKResult.Failure<string>(new VKError("Skip.Me", "ignored"))),
            CreateContext());

        fallbackCalled.Should().BeFalse();
        result.IsSuccess.Should().BeFalse();
        result.FirstError.Code.Should().Be("Skip.Me");
    }

    [Fact]
    public async Task ExecuteAsync_WhenPrimaryThrows_InvokesFallback()
    {
        var policy = new FallbackResiliencePolicy(
            (_, _, _) => Task.FromResult<object?>(VKResult.Success("recovered")),
            null);

        var result = await policy.ExecuteAsync<string>(
            (_, _) => throw new InvalidOperationException("boom"),
            CreateContext());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("recovered");
    }

    [Fact]
    public async Task ExecuteAsync_Void_WhenPrimaryFails_InvokesVoidFallback()
    {
        var policy = new FallbackResiliencePolicy(
            null,
            (_, _, _) => Task.FromResult(VKResult.Success()),
            logger: NullLogger.Instance);

        var result = await policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Failure(new VKError("Void.Err", "fail"))),
            CreateContext());

        result.IsSuccess.Should().BeTrue();
    }
}
