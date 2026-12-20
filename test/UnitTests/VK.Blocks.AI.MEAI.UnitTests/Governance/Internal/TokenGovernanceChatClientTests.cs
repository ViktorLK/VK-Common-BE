using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Moq;
using VK.Blocks.AI.MEAI.Governance.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Governance.Internal;

public sealed class TokenGovernanceChatClientTests : VKUnitTestBase
{
    private TokenGovernanceChatClient CreateSut(int maxContextTokens = 8192, bool includeTokenCounter = true) =>
        new(
            GetMockObject<IChatClient>(),
            includeTokenCounter ? GetMockObject<IVKTokenCounter>() : null,
            maxContextTokens);

    [Fact]
    public async Task GetResponseAsync_WhenWithinBudget_ForwardsAndSetsEstimatedTokens()
    {
        // Arrange
        var sut = CreateSut(maxContextTokens: 100);
        var innerMock = GetMock<IChatClient>();
        var counterMock = GetMock<IVKTokenCounter>();
        ChatOptions? capturedOptions = null;

        var messages = new List<ChatMessage> { new(ChatRole.User, "Hello") };
        counterMock.Setup(c => c.CountTokens("Hello", It.IsAny<string?>())).Returns(5);

        var chatResponse = new ChatResponse(new ChatMessage(ChatRole.Assistant, "Hi"))
        {
            Usage = new UsageDetails { InputTokenCount = 5, OutputTokenCount = 2, TotalTokenCount = 7 }
        };
        innerMock
            .Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(chatResponse);

        // Act
        var response = await sut.GetResponseAsync(messages, cancellationToken: CancellationToken.None);

        // Assert
        response.Text.Should().Be("Hi");
        capturedOptions.Should().NotBeNull();
        capturedOptions!.AdditionalProperties!["vk.estimatedTokens"].Should().Be(9);
    }

    [Fact]
    public async Task GetResponseAsync_WhenExceedsBudget_ThrowsAISecurityException()
    {
        // Arrange
        var sut = CreateSut(maxContextTokens: 10);
        var counterMock = GetMock<IVKTokenCounter>();
        var innerMock = GetMock<IChatClient>();

        var messages = new List<ChatMessage> { new(ChatRole.User, "Very long message") };
        counterMock.Setup(c => c.CountTokens("Very long message", It.IsAny<string?>())).Returns(50);

        // Act
        Func<Task> act = () => sut.GetResponseAsync(messages, cancellationToken: CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<AISecurityException>();
        innerMock.Verify(
            c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetResponseAsync_WhenTokenCounterIsNull_ForwardsWithZeroEstimatedTokens()
    {
        // Arrange
        var sut = CreateSut(maxContextTokens: 10, includeTokenCounter: false);
        var innerMock = GetMock<IChatClient>();
        ChatOptions? capturedOptions = null;

        var messages = new List<ChatMessage> { new(ChatRole.User, "Hello") };
        innerMock
            .Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Hi")));

        // Act
        var response = await sut.GetResponseAsync(messages, cancellationToken: CancellationToken.None);

        // Assert
        response.Text.Should().Be("Hi");
        capturedOptions.Should().NotBeNull();
        capturedOptions!.AdditionalProperties!["vk.estimatedTokens"].Should().Be(0);
    }
}
