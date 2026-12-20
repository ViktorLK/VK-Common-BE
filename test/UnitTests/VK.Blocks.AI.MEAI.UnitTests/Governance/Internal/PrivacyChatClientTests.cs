using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Moq;
using VK.Blocks.AI.MEAI.Governance.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Governance.Internal;

public sealed class PrivacyChatClientTests : VKUnitTestBase
{
    private PrivacyChatClient CreateSut() =>
        new(GetMockObject<IChatClient>(), GetMockObject<IVKPrivacyFilter>());

    [Fact]
    public async Task GetResponseAsync_WhenTextContainsPii_MasksTextAndPreservesNonTextContent()
    {
        // Arrange
        var sut = CreateSut();
        var innerMock = GetMock<IChatClient>();
        var filterMock = GetMock<IVKPrivacyFilter>();

        var dataContent = new DataContent(new byte[] { 1, 2, 3 }, "image/png");
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, new AIContent[]
            {
                new TextContent("Contact john@example.com"),
                dataContent
            })
        };

        filterMock
            .Setup(f => f.MaskAsync("Contact john@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKPrivacyMaskingResult("Contact [EMAIL_MASKED]", [])));

        IEnumerable<ChatMessage>? capturedMessages = null;
        innerMock
            .Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((msgs, _, _) => capturedMessages = msgs)
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")));

        // Act
        var response = await sut.GetResponseAsync(messages, cancellationToken: CancellationToken.None);

        // Assert
        response.Text.Should().Be("ok");
        capturedMessages.Should().NotBeNull();
        var msgList = new List<ChatMessage>(capturedMessages!);
        msgList.Should().HaveCount(1);
        msgList[0].Contents.Should().HaveCount(2);
        msgList[0].Contents[0].Should().BeOfType<TextContent>().Which.Text.Should().Be("Contact [EMAIL_MASKED]");
        msgList[0].Contents[1].Should().BeSameAs(dataContent);
    }

    [Fact]
    public async Task GetResponseAsync_WhenNoPiiMasked_ForwardsOriginalMessage()
    {
        // Arrange
        var sut = CreateSut();
        var innerMock = GetMock<IChatClient>();
        var filterMock = GetMock<IVKPrivacyFilter>();

        var original = new ChatMessage(ChatRole.User, "Hello world");
        var messages = new List<ChatMessage> { original };

        filterMock
            .Setup(f => f.MaskAsync("Hello world", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKPrivacyMaskingResult("Hello world", [])));

        IEnumerable<ChatMessage>? capturedMessages = null;
        innerMock
            .Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((msgs, _, _) => capturedMessages = msgs)
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "hi")));

        // Act
        await sut.GetResponseAsync(messages, cancellationToken: CancellationToken.None);

        // Assert
        capturedMessages.Should().ContainSingle().Which.Should().BeSameAs(original);
    }

    [Fact]
    public async Task GetStreamingResponseAsync_WhenTextContainsPii_MasksBeforeStreaming()
    {
        // Arrange
        var sut = CreateSut();
        var innerMock = GetMock<IChatClient>();
        var filterMock = GetMock<IVKPrivacyFilter>();

        var messages = new List<ChatMessage> { new(ChatRole.User, "My email is a@b.com") };

        filterMock
            .Setup(f => f.MaskAsync("My email is a@b.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKPrivacyMaskingResult("My email is [EMAIL_MASKED]", [])));

        innerMock
            .Setup(c => c.GetStreamingResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Returns(StreamUpdatesAsync());

        // Act
        var updates = new List<ChatResponseUpdate>();
        await foreach (var update in sut.GetStreamingResponseAsync(messages, cancellationToken: CancellationToken.None))
        {
            updates.Add(update);
        }

        // Assert
        updates.Should().ContainSingle();
        filterMock.Verify(f => f.MaskAsync("My email is a@b.com", It.IsAny<CancellationToken>()), Times.Once);
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> StreamUpdatesAsync(
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await Task.Yield();
        yield return new ChatResponseUpdate(ChatRole.Assistant, "chunk");
    }
}
