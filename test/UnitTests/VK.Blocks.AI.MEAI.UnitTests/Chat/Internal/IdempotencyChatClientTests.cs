using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Moq;
using VK.Blocks.AI.MEAI.Chat.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Chat.Internal;

public sealed class IdempotencyChatClientTests : VKUnitTestBase
{
    private IdempotencyChatClient CreateClient() => new(
        GetMockObject<IChatClient>(),
        GetMockObject<IVKAICache>(),
        GetMockObject<IVKJsonSerializer>());
    [Fact]
    public async Task GetResponseAsync_WhenCacheMiss_CallsInnerClientAndCachesResponse()
    {
        // Arrange
        var messages = new[] { new ChatMessage(ChatRole.User, "Hello") };
        var expected = new ChatResponse(new ChatMessage(ChatRole.Assistant, "Hi")) { ModelId = "gpt-4o" };

        GetMock<IVKAICache>()
            .Setup(c => c.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<string>(VKAIErrors.EngineError("Cache miss")));
        GetMock<IChatClient>()
            .Setup(c => c.GetResponseAsync(messages, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);
        GetMock<IVKJsonSerializer>()
            .Setup(s => s.Serialize(It.IsAny<object>()))
            .Returns("{\"cached\":true}");

        var sut = CreateClient();

        // Act
        var result = await sut.GetResponseAsync(messages, null, CancellationToken.None);

        // Assert
        result.Should().BeSameAs(expected);
        GetMock<IChatClient>().Verify(c => c.GetResponseAsync(messages, null, It.IsAny<CancellationToken>()), Times.Once);
        GetMock<IVKAICache>().Verify(c => c.SetAsync(It.IsAny<string>(), "{\"cached\":true}", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetResponseAsync_WithTurnId_UsesTurnIdCacheKey()
    {
        // Arrange
        var messages = new[] { new ChatMessage(ChatRole.User, "Hello") };
        var options = new ChatOptions
        {
            ModelId = "gpt-4o",
            AdditionalProperties = new AdditionalPropertiesDictionary { ["vk.turnId"] = "turn-123" }
        };
        var expected = new ChatResponse(new ChatMessage(ChatRole.Assistant, "Hi"));

        GetMock<IVKAICache>()
            .Setup(c => c.GetAsync(It.Is<string>(k => k.StartsWith("ai:idempotency:turn:", StringComparison.Ordinal) && k.EndsWith(":turn-123:gpt-4o", StringComparison.Ordinal)), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<string>(VKAIErrors.EngineError("Cache miss")));
        GetMock<IChatClient>()
            .Setup(c => c.GetResponseAsync(messages, options, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);
        GetMock<IVKJsonSerializer>()
            .Setup(s => s.Serialize(It.IsAny<object>()))
            .Returns("{}");

        var sut = CreateClient();

        // Act
        await sut.GetResponseAsync(messages, options, CancellationToken.None);

        // Assert
        GetMock<IVKAICache>().Verify(c => c.GetAsync(It.Is<string>(k => k.StartsWith("ai:idempotency:turn:", StringComparison.Ordinal) && k.EndsWith(":turn-123:gpt-4o", StringComparison.Ordinal)), It.IsAny<CancellationToken>()), Times.Once);
        GetMock<IVKAICache>().Verify(c => c.SetAsync(It.Is<string>(k => k.StartsWith("ai:idempotency:turn:", StringComparison.Ordinal) && k.EndsWith(":turn-123:gpt-4o", StringComparison.Ordinal)), "{}", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetStreamingResponseAsync_WhenCacheMiss_StreamsFromInnerClientAndCaches()
    {
        // Arrange
        var messages = new[] { new ChatMessage(ChatRole.User, "Hello") };
        var updates = new[]
        {
            new ChatResponseUpdate(ChatRole.Assistant, "Hel"),
            new ChatResponseUpdate(ChatRole.Assistant, "lo")
        };

        GetMock<IVKAICache>()
            .Setup(c => c.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<string>(VKAIErrors.EngineError("Cache miss")));
        GetMock<IChatClient>()
            .Setup(c => c.GetStreamingResponseAsync(messages, null, It.IsAny<CancellationToken>()))
            .Returns(ToAsyncEnumerable(updates));
        GetMock<IVKJsonSerializer>()
            .Setup(s => s.Serialize(It.IsAny<object>()))
            .Returns("{}");

        var sut = CreateClient();

        // Act
        var received = new List<ChatResponseUpdate>();
        await foreach (var update in sut.GetStreamingResponseAsync(messages, null, CancellationToken.None))
        {
            received.Add(update);
        }

        // Assert
        received.Should().HaveCount(2);
        GetMock<IVKAICache>().Verify(c => c.SetAsync(It.IsAny<string>(), "{}", It.IsAny<CancellationToken>()), Times.Once);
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
