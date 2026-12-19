using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using VK.Blocks.AI.Guardrails.Content.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Guardrails.Content.Internal;

public sealed class GovernanceChatDecoratorTests : VKUnitTestBase
{
    private GovernanceChatDecorator CreateSut(bool? enableContentFilter = true)
    {
        var options = new VKContentOptions
        {
            EnableContentFilter = enableContentFilter
        };

        return new GovernanceChatDecorator(
            GetMockObject<IVKChatEngine>(),
            GetMockObject<IVKModerationEngine>(),
            options,
            NullLogger<GovernanceChatDecorator>.Instance);
    }

    [Fact]
    public async Task SendAsync_ContentFilterDisabled_BypassesModeratorAndCallsInnerEngine()
    {
        // Arrange
        var sut = CreateSut(enableContentFilter: false);
        var history = new[] { VKChatMessage.FromText(VKChatRole.User, "Hello") };
        var expectedResponse = new VKChatResponse
        {
            Message = VKChatMessage.FromText(VKChatRole.Assistant, "Hi there")
        };

        GetMock<IVKChatEngine>()
            .Setup(x => x.SendAsync(history, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(expectedResponse));

        // Act
        var result = await sut.SendAsync(history);

        // Assert
        result.Should().BeSuccessWithValue(expectedResponse);
        GetMock<IVKModerationEngine>().Verify(
            x => x.CheckContentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SendAsync_FlaggedInputUserMessage_ReturnsSafetyViolationWithoutCallingInnerEngine()
    {
        // Arrange
        var sut = CreateSut(enableContentFilter: true);
        var history = new[] { VKChatMessage.FromText(VKChatRole.User, "Unsafe input") };
        var flaggedResult = new VKModerationResult
        {
            IsFlagged = true,
            FlaggedReason = "Hate speech"
        };

        GetMock<IVKModerationEngine>()
            .Setup(x => x.CheckContentAsync("Unsafe input", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(flaggedResult));

        // Act
        var result = await sut.SendAsync(history);

        // Assert
        result.Should().BeFailure("AI.SafetyViolation");
        GetMock<IVKChatEngine>().Verify(
            x => x.SendAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SendAsync_InputModerationFails_PropagatesModerationFailure()
    {
        // Arrange
        var sut = CreateSut(enableContentFilter: true);
        var history = new[] { VKChatMessage.FromText(VKChatRole.User, "Hello") };

        GetMock<IVKModerationEngine>()
            .Setup(x => x.CheckContentAsync("Hello", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKModerationResult>(VKAIErrors.ServiceUnavailable));

        // Act
        var result = await sut.SendAsync(history);

        // Assert
        result.Should().BeFailure(VKAIErrors.ServiceUnavailable);
        GetMock<IVKChatEngine>().Verify(
            x => x.SendAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SendAsync_InnerEngineFails_ReturnsInnerFailureWithoutModeratingOutput()
    {
        // Arrange
        var sut = CreateSut(enableContentFilter: true);
        var history = new[] { VKChatMessage.FromText(VKChatRole.User, "Safe input") };

        GetMock<IVKModerationEngine>()
            .Setup(x => x.CheckContentAsync("Safe input", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKModerationResult { IsFlagged = false }));

        GetMock<IVKChatEngine>()
            .Setup(x => x.SendAsync(history, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKChatResponse>(VKAIErrors.ProviderError));

        // Act
        var result = await sut.SendAsync(history);

        // Assert
        result.Should().BeFailure(VKAIErrors.ProviderError);
        GetMock<IVKModerationEngine>().Verify(
            x => x.CheckContentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SendAsync_FlaggedOutputAssistantMessage_ReturnsSafetyViolation()
    {
        // Arrange
        var sut = CreateSut(enableContentFilter: true);
        var history = new[] { VKChatMessage.FromText(VKChatRole.User, "Safe input") };
        var innerResponse = new VKChatResponse
        {
            Message = VKChatMessage.FromText(VKChatRole.Assistant, "Unsafe output")
        };

        GetMock<IVKModerationEngine>()
            .Setup(x => x.CheckContentAsync("Safe input", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKModerationResult { IsFlagged = false }));

        GetMock<IVKChatEngine>()
            .Setup(x => x.SendAsync(history, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(innerResponse));

        GetMock<IVKModerationEngine>()
            .Setup(x => x.CheckContentAsync("Unsafe output", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKModerationResult { IsFlagged = true, FlaggedReason = "Harmful output" }));

        // Act
        var result = await sut.SendAsync(history);

        // Assert
        result.Should().BeFailure("AI.SafetyViolation");
    }

    [Fact]
    public async Task SendAsync_InputAndOutputPassModeration_ReturnsInnerResponse()
    {
        // Arrange
        var sut = CreateSut(enableContentFilter: true);
        var history = new[] { VKChatMessage.FromText(VKChatRole.User, "Safe input") };
        var innerResponse = new VKChatResponse
        {
            Message = VKChatMessage.FromText(VKChatRole.Assistant, "Safe output")
        };

        GetMock<IVKModerationEngine>()
            .Setup(x => x.CheckContentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKModerationResult { IsFlagged = false }));

        GetMock<IVKChatEngine>()
            .Setup(x => x.SendAsync(history, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(innerResponse));

        // Act
        var result = await sut.SendAsync(history);

        // Assert
        result.Should().BeSuccessWithValue(innerResponse);
        GetMock<IVKModerationEngine>().Verify(
            x => x.CheckContentAsync("Safe input", It.IsAny<CancellationToken>()),
            Times.Once);
        GetMock<IVKModerationEngine>().Verify(
            x => x.CheckContentAsync("Safe output", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SendStreamingAsync_ContentFilterDisabled_StreamsInnerChunksWithoutModerating()
    {
        // Arrange
        var sut = CreateSut(enableContentFilter: false);
        var history = new[] { VKChatMessage.FromText(VKChatRole.User, "Hello") };
        var chunks = new[]
        {
            VKResult.Success(new VKChatStreamingResponse { Delta = "Hello " }),
            VKResult.Success(new VKChatStreamingResponse { Delta = "world", IsFinal = true })
        };

        GetMock<IVKChatEngine>()
            .Setup(x => x.SendStreamingAsync(history, null, It.IsAny<CancellationToken>()))
            .Returns(ToAsyncEnumerable(chunks));

        // Act
        var received = new List<VKResult<VKChatStreamingResponse>>();
        await foreach (var chunk in sut.SendStreamingAsync(history))
        {
            received.Add(chunk);
        }

        // Assert
        received.Should().HaveCount(2);
        received[0].Should().BeSuccess();
        received[0].Value.Delta.Should().Be("Hello ");
        received[1].Should().BeSuccess();
        received[1].Value.Delta.Should().Be("world");
        GetMock<IVKModerationEngine>().Verify(
            x => x.CheckContentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SendStreamingAsync_FlaggedInput_YieldsSafetyViolationAndStops()
    {
        // Arrange
        var sut = CreateSut(enableContentFilter: true);
        var history = new[] { VKChatMessage.FromText(VKChatRole.User, "Unsafe stream prompt") };

        GetMock<IVKModerationEngine>()
            .Setup(x => x.CheckContentAsync("Unsafe stream prompt", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKModerationResult { IsFlagged = true, FlaggedReason = "Blocked" }));

        // Act
        var received = new List<VKResult<VKChatStreamingResponse>>();
        await foreach (var chunk in sut.SendStreamingAsync(history))
        {
            received.Add(chunk);
        }

        // Assert
        received.Should().ContainSingle();
        received[0].Should().BeFailure("AI.SafetyViolation");
        GetMock<IVKChatEngine>().Verify(
            x => x.SendStreamingAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SendStreamingAsync_InputPassesModeration_StreamsInnerChunks()
    {
        // Arrange
        var sut = CreateSut(enableContentFilter: true);
        var history = new[] { VKChatMessage.FromText(VKChatRole.User, "Safe stream prompt") };
        var chunks = new[]
        {
            VKResult.Success(new VKChatStreamingResponse { Delta = "Chunk 1" }),
            VKResult.Success(new VKChatStreamingResponse { Delta = "Chunk 2", IsFinal = true })
        };

        GetMock<IVKModerationEngine>()
            .Setup(x => x.CheckContentAsync("Safe stream prompt", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKModerationResult { IsFlagged = false }));

        GetMock<IVKChatEngine>()
            .Setup(x => x.SendStreamingAsync(history, null, It.IsAny<CancellationToken>()))
            .Returns(ToAsyncEnumerable(chunks));

        // Act
        var received = new List<VKResult<VKChatStreamingResponse>>();
        await foreach (var chunk in sut.SendStreamingAsync(history))
        {
            received.Add(chunk);
        }

        // Assert
        received.Should().HaveCount(2);
        received[0].Should().BeSuccess();
        received[0].Value.Delta.Should().Be("Chunk 1");
        received[1].Should().BeSuccess();
        received[1].Value.Delta.Should().Be("Chunk 2");
    }

    private static async IAsyncEnumerable<VKResult<VKChatStreamingResponse>> ToAsyncEnumerable(
        IEnumerable<VKResult<VKChatStreamingResponse>> items,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return item;
        }
    }
}
