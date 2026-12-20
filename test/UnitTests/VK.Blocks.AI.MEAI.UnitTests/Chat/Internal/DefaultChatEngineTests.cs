using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VK.Blocks.AI.MEAI.Chat.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Chat.Internal;

public sealed class DefaultChatEngineTests : VKUnitTestBase
{
    private DefaultChatEngine CreateEngine() => new(
        GetMockObject<IChatClient>(),
        GetMockObject<IVKJsonSerializer>(),
        new ServiceCollection().BuildServiceProvider());
    [Fact]
    public async Task SendAsync_WhenClientSucceeds_ReturnsSuccessWithMappedResponse()
    {
        // Arrange
        var messages = new[] { new VKChatMessage { Role = VKChatRole.User, Content = "Hi" } };
        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, "Hello!"))
        {
            ModelId = "gpt-4o"
        };

        GetMock<IChatClient>()
            .Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        var sut = CreateEngine();

        // Act
        var result = await sut.SendAsync(messages, null, CancellationToken.None);

        // Assert
        result.Should().BeSuccess();
        result.Value.Message.Content.Should().Be("Hello!");
        result.Value.Message.ModelId.Should().Be("gpt-4o");
    }

    [Fact]
    public async Task SendAsync_WhenClientThrows_ReturnsFailure()
    {
        // Arrange
        var messages = new[] { new VKChatMessage { Role = VKChatRole.User, Content = "Hi" } };
        GetMock<IChatClient>()
            .Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Provider error"));

        var sut = CreateEngine();

        // Act
        var result = await sut.SendAsync(messages, null, CancellationToken.None);

        // Assert
        result.Should().BeFailure();
    }

    [Fact]
    public async Task SendStreamingAsync_WhenClientStreams_YieldsSuccessChunks()
    {
        // Arrange
        var messages = new[] { new VKChatMessage { Role = VKChatRole.User, Content = "Hi" } };
        var updates = new[]
        {
            new ChatResponseUpdate(ChatRole.Assistant, "Hel"),
            new ChatResponseUpdate(ChatRole.Assistant, "lo")
        };

        GetMock<IChatClient>()
            .Setup(c => c.GetStreamingResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Returns(ToAsyncEnumerable(updates));

        var sut = CreateEngine();

        // Act
        var chunks = new List<VKResult<VKChatStreamingResponse>>();
        await foreach (var chunk in sut.SendStreamingAsync(messages, null, CancellationToken.None))
        {
            chunks.Add(chunk);
        }

        // Assert
        chunks.Should().NotBeEmpty();
        chunks.Should().AllSatisfy(c => c.IsSuccess.Should().BeTrue());
    }

    [Fact]
    public async Task SendStreamingAsync_WhenInitThrows_YieldsFailureAndStops()
    {
        // Arrange
        var messages = new[] { new VKChatMessage { Role = VKChatRole.User, Content = "Hi" } };
        GetMock<IChatClient>()
            .Setup(c => c.GetStreamingResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("Stream init failed"));

        var sut = CreateEngine();

        // Act
        var chunks = new List<VKResult<VKChatStreamingResponse>>();
        await foreach (var chunk in sut.SendStreamingAsync(messages, null, CancellationToken.None))
        {
            chunks.Add(chunk);
        }

        // Assert
        chunks.Should().ContainSingle();
        chunks[0].Should().BeFailure();
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> ToAsyncEnumerable(IEnumerable<ChatResponseUpdate> items)
    {
        foreach (var item in items)
        {
            yield return item;
        }
        await Task.CompletedTask;
    }
}
