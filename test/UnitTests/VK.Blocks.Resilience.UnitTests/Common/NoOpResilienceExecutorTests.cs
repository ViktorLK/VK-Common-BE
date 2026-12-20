using FluentAssertions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common.Internal;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Common;

public sealed class NoOpResilienceExecutorTests
{
    private readonly NoOpResilienceExecutor _executor = new();

    [Fact]
    public async Task ExecuteAsync_Task_ExecutesActionAndReturnsResult()
    {
        var result = await _executor.ExecuteAsync("test", _ => Task.FromResult(42));
        result.Should().Be(42);
    }

    [Fact]
    public async Task ExecuteAsync_Task_WhenCancelled_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = async () => await _executor.ExecuteAsync("test", _ => Task.FromResult(42), cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ExecuteAsync_ValueTask_ExecutesActionAndReturnsResult()
    {
        var result = await _executor.ExecuteAsync("test", _ => ValueTask.FromResult("ok"));
        result.Should().Be("ok");
    }

    [Fact]
    public async Task ExecuteAsync_ValueTask_WhenCancelled_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = async () => await _executor.ExecuteAsync("test", _ => ValueTask.FromResult("ok"), cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ExecuteResultAsync_ExecutesActionAndReturnsResult()
    {
        var result = await _executor.ExecuteResultAsync("test", _ => Task.FromResult(VKResult.Success("done")));
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("done");
    }

    [Fact]
    public async Task ExecuteResultAsync_WhenCancelled_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = async () => await _executor.ExecuteResultAsync("test", _ => Task.FromResult(VKResult.Success("done")), cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
