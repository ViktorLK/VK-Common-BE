using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common;
using VK.Blocks.Resilience.Common.Internal;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Common;

public sealed class DefaultResilienceExecutorTests
{
    [Fact]
    public async Task ExecuteAsync_WhenNoPipelineFound_ExecutesActionDirectly()
    {
        var registry = new Mock<IVKPolicyRegistry>();
        IVKResiliencePipeline? outPipeline = null;
        registry.Setup(r => r.TryGetPipeline(It.IsAny<string>(), out outPipeline)).Returns(false);

        var executor = new DefaultResilienceExecutor(registry.Object, NullLogger<DefaultResilienceExecutor>.Instance);

        var result = await executor.ExecuteAsync("missing", _ => Task.FromResult(123));
        result.Should().Be(123);
    }

    [Fact]
    public async Task ExecuteAsync_ValueTask_WhenNoPipelineFound_ExecutesActionDirectly()
    {
        var registry = new Mock<IVKPolicyRegistry>();
        IVKResiliencePipeline? outPipeline = null;
        registry.Setup(r => r.TryGetPipeline(It.IsAny<string>(), out outPipeline)).Returns(false);

        var executor = new DefaultResilienceExecutor(registry.Object);

        var result = await executor.ExecuteAsync("missing", _ => ValueTask.FromResult("ok"));
        result.Should().Be("ok");
    }

    [Fact]
    public async Task ExecuteResultAsync_WhenVKPipelineFound_ExecutesThroughPipeline()
    {
        var pipeline = new DefaultResiliencePipeline("test", Array.Empty<IVKResiliencePolicy>());
        var registry = new Mock<IVKPolicyRegistry>();
        IVKResiliencePipeline? outPipeline = pipeline;
        registry.Setup(r => r.TryGetPipeline("test", out outPipeline)).Returns(true);

        var executor = new DefaultResilienceExecutor(registry.Object);

        var result = await executor.ExecuteResultAsync("test", _ => Task.FromResult(VKResult.Success("ok")));
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("ok");
    }

    [Fact]
    public async Task ExecuteAsync_WhenVKPipelineFails_ThrowsVKResilienceRejectedException()
    {
        var failingPolicy = new Mock<IVKResiliencePolicy>();
        failingPolicy.SetupGet(p => p.Metadata).Returns(new VKResilienceMetadata { StrategyName = "Fail", Order = 1 });
        failingPolicy.Setup(p => p.ExecuteAsync(
                It.IsAny<Func<VKResilienceContext, CancellationToken, Task<VKResult<int>>>>(),
                It.IsAny<VKResilienceContext>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<int>(new VKError("Test.Fail", "Pipeline failed")));

        var pipeline = new DefaultResiliencePipeline("test", new[] { failingPolicy.Object });
        var registry = new Mock<IVKPolicyRegistry>();
        IVKResiliencePipeline? outPipeline = pipeline;
        registry.Setup(r => r.TryGetPipeline("test", out outPipeline)).Returns(true);

        var executor = new DefaultResilienceExecutor(registry.Object);

        var act = async () => await executor.ExecuteAsync("test", _ => Task.FromResult(1));
        await act.Should().ThrowAsync<VKResilienceRejectedException>().WithMessage("*Pipeline failed*");
    }
}
