using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.AI.MEAI.Chat.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Chat.Internal;

public sealed class AuditChatClientTests : VKUnitTestBase
{
    private AuditChatClient CreateWithNullLogger(TimeProvider? timeProvider = null)
    {
        return new AuditChatClient(
            GetMockObject<IChatClient>(),
            NullLogger<AuditChatClient>.Instance,
            timeProvider);
    }

    [Fact]
    public async Task GetResponseAsync_WhenInnerClientSucceeds_ReturnsResponse()
    {
        // Arrange
        var messages = new[] { new ChatMessage(ChatRole.User, "Hello") };
        var expected = new ChatResponse(new ChatMessage(ChatRole.Assistant, "Hi"))
        {
            ModelId = "gpt-4o",
            Usage = new UsageDetails { InputTokenCount = 10, OutputTokenCount = 5 }
        };
        GetMock<IChatClient>()
            .Setup(c => c.GetResponseAsync(messages, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var sut = CreateWithNullLogger();

        // Act
        var result = await sut.GetResponseAsync(messages, null, CancellationToken.None);

        // Assert
        result.Should().BeSameAs(expected);
        GetMock<IChatClient>().Verify(c => c.GetResponseAsync(messages, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetResponseAsync_WhenInnerClientThrows_RethrowsException()
    {
        // Arrange
        var messages = new[] { new ChatMessage(ChatRole.User, "Hello") };
        GetMock<IChatClient>()
            .Setup(c => c.GetResponseAsync(messages, null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Boom"));

        var sut = CreateWithNullLogger();

        // Act
        Func<Task> act = () => sut.GetResponseAsync(messages, null, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Boom");
    }

    [Fact]
    public async Task GetStreamingResponseAsync_WhenInnerClientStreams_YieldsAllUpdates()
    {
        // Arrange
        var messages = new[] { new ChatMessage(ChatRole.User, "Hello") };
        var updates = new[]
        {
            new ChatResponseUpdate(ChatRole.Assistant, "Hel"),
            new ChatResponseUpdate(ChatRole.Assistant, "lo")
        };

        GetMock<IChatClient>()
            .Setup(c => c.GetStreamingResponseAsync(messages, null, It.IsAny<CancellationToken>()))
            .Returns(ToAsyncEnumerable(updates));

        var sut = CreateWithNullLogger();

        // Act
        var received = new List<ChatResponseUpdate>();
        await foreach (var update in sut.GetStreamingResponseAsync(messages, null, CancellationToken.None))
        {
            received.Add(update);
        }

        // Assert
        received.Should().HaveCount(2);
        received[0].Text.Should().Be("Hel");
        received[1].Text.Should().Be("lo");
    }

    [Fact]
    public async Task GetStreamingResponseAsync_WhenInitThrows_RethrowsException()
    {
        // Arrange
        var messages = new[] { new ChatMessage(ChatRole.User, "Hello") };
        GetMock<IChatClient>()
            .Setup(c => c.GetStreamingResponseAsync(messages, null, It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("Init failed"));

        var sut = CreateWithNullLogger();

        // Act
        Func<Task> act = async () =>
        {
            await foreach (var _ in sut.GetStreamingResponseAsync(messages, null, CancellationToken.None))
            {
            }
        };

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Init failed");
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
