using System;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Psyche.UnitTests.Builders;
using VK.Blocks.AI.Psyche.Weaving.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche.UnitTests.Weaving;

public sealed class DefaultWeavingStageTests : VKUnitTestBase
{
    private sealed class DummyTask : IVKWeavingPipelineTask
    {
        public VKPipelineSchedule Schedule => new(1);
        public Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
        {
            context.ResponseBuilder.Messages.Add(new VKChatMessage { Role = VKChatRole.User, Content = "hello" });
            return Task.FromResult(VKResult.Success());
        }
    }

    [Fact]
    public async Task ExecuteAsync_ExecutesWeavingTasksSuccessfully()
    {
        // Arrange
        var tasks = new List<IVKWeavingPipelineTask> { new DummyTask() };
        var stage = new DefaultWeavingStage(tasks, TimeProvider.System, GetMockObject<ILogger<DefaultWeavingStage>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("hello").BuildContext();

        // Act
        var result = await stage.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeSuccess();
        context.ResponseBuilder.Messages.Should().ContainSingle();
    }

    [Fact]
    public async Task ExecuteAsync_WhenNoMessagesGenerated_ReturnsNoTapestryError()
    {
        // Arrange
        var stage = new DefaultWeavingStage([], TimeProvider.System, GetMockObject<ILogger<DefaultWeavingStage>>());
        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("hello").BuildContext();

        // Act
        var result = await stage.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeFailure(VKWeavingErrors.NoTapestry);
    }

    [Fact]
    public async Task ExecuteAsync_WhenWeaveOnly_MarksContextCompleted()
    {
        // Arrange
        var tasks = new List<IVKWeavingPipelineTask> { new DummyTask() };
        var stage = new DefaultWeavingStage(tasks, TimeProvider.System, GetMockObject<ILogger<DefaultWeavingStage>>());

        var (context, _) = new VKPsycheRequestBuilder()
            .WithUserInput("hello")
            .WithWeaveOnly()
            .BuildContext();

        // Act
        var result = await stage.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeSuccess();
        context.IsCompleted.Should().BeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_WhenContextIsAborted_ReturnsFailureImmediately()
    {
        // Arrange
        var stage = new DefaultWeavingStage([], TimeProvider.System, GetMockObject<ILogger<DefaultWeavingStage>>());
        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("hello").BuildContext();
        context.Abort();

        // Act
        var result = await stage.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeFailure(VKPipelineErrors.Aborted);
    }
}
