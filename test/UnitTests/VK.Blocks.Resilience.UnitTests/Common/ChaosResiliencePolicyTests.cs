using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common;
using VK.Blocks.Resilience.Chaos.Internal;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Common;

public sealed class ChaosResiliencePolicyTests
{
    private static VKResilienceContext CreateContext() => new() { OperationKey = "test-op" };

    [Fact]
    public void Metadata_IsPopulated()
    {
        var policy = new ChaosResiliencePolicy(0.5, TimeSpan.FromMilliseconds(100), order: 900);
        policy.Metadata.StrategyName.Should().Be("Chaos");
        policy.Metadata.Order.Should().Be(900);
        policy.InjectionRate.Should().Be(0.5);
        policy.InjectedLatency.Should().Be(TimeSpan.FromMilliseconds(100));
    }

    [Fact]
    public async Task ExecuteAsync_WhenInjectionRateZero_ExecutesActionNormally()
    {
        var policy = new ChaosResiliencePolicy(0.0);
        var result = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("ok")), CreateContext());
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("ok");
    }

    [Fact]
    public async Task ExecuteAsync_WhenRandomAboveRate_ExecutesActionNormally()
    {
        var policy = new ChaosResiliencePolicy(0.3, randomProvider: () => 0.5);
        var result = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("ok")), CreateContext());
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("ok");
    }

    [Fact]
    public async Task ExecuteAsync_WhenNoFaultGeneratorsAndTriggered_ReturnsChaosInjectedFault()
    {
        var policy = new ChaosResiliencePolicy(1.0, randomProvider: () => 0.0, logger: NullLogger.Instance);
        var result = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("ok")), CreateContext());
        result.IsSuccess.Should().BeFalse();
        result.FirstError.Should().Be(VKResilienceErrors.ChaosInjectedFault);
    }

    [Fact]
    public async Task ExecuteAsync_WhenExceptionGeneratorTriggers_ThrowsException()
    {
        var policy = new ChaosResiliencePolicy(
            1.0,
            exceptionGenerator: _ => new InvalidOperationException("chaos boom"),
            randomProvider: () => 0.0,
            logger: NullLogger.Instance);

        var act = async () => await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("ok")), CreateContext());
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("chaos boom");
    }

    [Fact]
    public async Task ExecuteAsync_WhenErrorGeneratorTriggers_ReturnsFailure()
    {
        var expectedError = new VKError("Chaos.Custom", "custom chaos error");
        var policy = new ChaosResiliencePolicy(
            1.0,
            errorGenerator: _ => expectedError,
            randomProvider: () => 0.0,
            logger: NullLogger.Instance);

        var result = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("ok")), CreateContext());
        result.IsSuccess.Should().BeFalse();
        result.FirstError.Should().Be(expectedError);
    }

    [Fact]
    public async Task ExecuteAsync_WhenLatencyInjected_DelaysAndExecutesAction()
    {
        var policy = new ChaosResiliencePolicy(
            1.0,
            injectedLatency: TimeSpan.FromMilliseconds(1),
            randomProvider: () => 0.0,
            logger: NullLogger.Instance);

        var result = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success("ok")), CreateContext());
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("ok");
    }

    [Fact]
    public async Task ExecuteAsync_Void_WhenTriggered_ReturnsChaosInjectedFault()
    {
        var policy = new ChaosResiliencePolicy(1.0, randomProvider: () => 0.0);
        var result = await policy.ExecuteAsync((_, _) => Task.FromResult(VKResult.Success()), CreateContext());
        result.IsSuccess.Should().BeFalse();
        result.FirstError.Should().Be(VKResilienceErrors.ChaosInjectedFault);
    }
}
