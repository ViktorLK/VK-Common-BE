using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using VK.Blocks.Workflow.Compensation.Internal;

namespace VK.Blocks.Workflow.UnitTests.Compensation;

public sealed class DefaultWorkflowCompensationExecutorTests
{
    public sealed record TestContext(string OrderId);

    [Fact]
    public async Task ExecuteWithRetryAsync_WhenSucceedsOnFirstAttempt_ShouldReturnSuccessWithoutDelay()
    {
        var options = new VKCompensationOptions { MaxRetries = 3, RetryBaseDelayMs = 100 };
        var executor = new DefaultWorkflowCompensationExecutor(
            options,
            NullLogger<DefaultWorkflowCompensationExecutor>.Instance,
            new VKFakeTimeProvider());

        var handlerMock = new Mock<IVKWorkflowCompensationHandler<TestContext>>();
        handlerMock
            .Setup(h => h.CompensateAsync(It.IsAny<TestContext>(), It.IsAny<VKError>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success());

        var result = await executor.ExecuteWithRetryAsync(
            handlerMock.Object,
            new TestContext("ORD-1"),
            VKError.Failure("Test.Failed", "boom"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        handlerMock.Verify(
            h => h.CompensateAsync(It.IsAny<TestContext>(), It.IsAny<VKError>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ExecuteWithRetryAsync_WhenFailsThenSucceeds_ShouldRetryAndSucceed()
    {
        var options = new VKCompensationOptions { MaxRetries = 3, RetryBaseDelayMs = 0 };
        var executor = new DefaultWorkflowCompensationExecutor(
            options,
            NullLogger<DefaultWorkflowCompensationExecutor>.Instance);

        var attempts = 0;
        var handlerMock = new Mock<IVKWorkflowCompensationHandler<TestContext>>();
        handlerMock
            .Setup(h => h.CompensateAsync(It.IsAny<TestContext>(), It.IsAny<VKError>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                attempts++;
                if (attempts == 1)
                {
                    return VKResult.Failure(VKError.Failure("Comp.Temp", "temporary failure"));
                }

                if (attempts == 2)
                {
                    throw new InvalidOperationException("transient exception");
                }

                return VKResult.Success();
            });

        var result = await executor.ExecuteWithRetryAsync(
            handlerMock.Object,
            new TestContext("ORD-2"),
            VKError.Failure("Test.Failed", "boom"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        attempts.Should().Be(3);
    }

    [Fact]
    public async Task ExecuteWithRetryAsync_WhenAllAttemptsFail_ShouldReturnCompensationFailedError()
    {
        var options = new VKCompensationOptions { MaxRetries = 2, RetryBaseDelayMs = 0 };
        var executor = new DefaultWorkflowCompensationExecutor(
            options,
            NullLogger<DefaultWorkflowCompensationExecutor>.Instance);

        var handlerMock = new Mock<IVKWorkflowCompensationHandler<TestContext>>();
        handlerMock
            .Setup(h => h.CompensateAsync(It.IsAny<TestContext>(), It.IsAny<VKError>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure(VKError.Failure("Comp.Error", "still failing")));

        var result = await executor.ExecuteWithRetryAsync(
            handlerMock.Object,
            new TestContext("ORD-3"),
            VKError.Failure("Test.Failed", "boom"),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKWorkflowErrors.CompensationFailed.Code);
        handlerMock.Verify(
            h => h.CompensateAsync(It.IsAny<TestContext>(), It.IsAny<VKError>(), It.IsAny<CancellationToken>()),
            Times.Exactly(3));
    }

    [Fact]
    public async Task ExecuteWithRetryAsync_WhenCancelled_ShouldPropagateOperationCanceledException()
    {
        var options = new VKCompensationOptions { MaxRetries = 3, RetryBaseDelayMs = 100 };
        var executor = new DefaultWorkflowCompensationExecutor(
            options,
            NullLogger<DefaultWorkflowCompensationExecutor>.Instance);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var handlerMock = new Mock<IVKWorkflowCompensationHandler<TestContext>>();
        handlerMock
            .Setup(h => h.CompensateAsync(It.IsAny<TestContext>(), It.IsAny<VKError>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        var act = () => executor.ExecuteWithRetryAsync(
            handlerMock.Object,
            new TestContext("ORD-4"),
            VKError.Failure("Test.Failed", "boom"),
            cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
