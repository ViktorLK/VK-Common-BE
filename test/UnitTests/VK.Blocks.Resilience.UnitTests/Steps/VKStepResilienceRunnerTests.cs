using FluentAssertions;
using Moq;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Steps;

public sealed class VKStepResilienceRunnerTests
{
    [Fact]
    public async Task ExecuteWithResilienceAsync_DelegatesToExecutorWithProfileName()
    {
        var policy = VKStepResiliencePolicy.Default.WithProfile("ai-llm");
        var executorMock = new Mock<IVKResilienceExecutor>();
        executorMock
            .Setup(e => e.ExecuteResultAsync(
                "ai-llm",
                It.IsAny<Func<CancellationToken, Task<VKResult<string>>>>(),
                It.IsAny<CancellationToken>()))
            .Returns((string _, Func<CancellationToken, Task<VKResult<string>>> action, CancellationToken ct) => action(ct));

        var result = await policy.ExecuteWithResilienceAsync(
            _ => Task.FromResult(VKResult.Success("ok")),
            executorMock.Object,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("ok");
        executorMock.Verify(
            e => e.ExecuteResultAsync("ai-llm", It.IsAny<Func<CancellationToken, Task<VKResult<string>>>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ExecuteWithResilienceAsync_WhenExecutorReturnsFailure_PropagatesFailure()
    {
        var policy = VKStepResiliencePolicy.Default.WithProfile("ext-api");
        var executorMock = new Mock<IVKResilienceExecutor>();
        executorMock
            .Setup(e => e.ExecuteResultAsync(
                "ext-api",
                It.IsAny<Func<CancellationToken, Task<VKResult<string>>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<string>(VKResilienceErrors.CircuitBreakerOpen));

        var result = await policy.ExecuteWithResilienceAsync(
            _ => Task.FromResult(VKResult.Success("should-not-run")),
            executorMock.Object,
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.FirstError.Should().Be(VKResilienceErrors.CircuitBreakerOpen);
    }

    [Fact]
    public async Task ExecuteWithResilienceAsync_WhenArgumentsAreNull_ThrowsArgumentNullException()
    {
        var policy = VKStepResiliencePolicy.Default;
        var executorMock = new Mock<IVKResilienceExecutor>();

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            ((VKStepResiliencePolicy)null!).ExecuteWithResilienceAsync(
                _ => Task.FromResult(VKResult.Success("ok")),
                executorMock.Object,
                CancellationToken.None));

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            policy.ExecuteWithResilienceAsync<string>(
                null!,
                executorMock.Object,
                CancellationToken.None));

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            policy.ExecuteWithResilienceAsync(
                _ => Task.FromResult(VKResult.Success("ok")),
                null!,
                CancellationToken.None));
    }
}
