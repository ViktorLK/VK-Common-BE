using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VK.Blocks.AI.MEAI.Text.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Text.Internal;

public sealed class DefaultTextEngineTests : VKUnitTestBase
{
    private DefaultTextEngine CreateSut()
        => new(
            GetMockObject<IChatClient>(),
            new ServiceCollection().BuildServiceProvider());

    [Fact]
    public async Task GenerateAsync_WhenValidPrompt_ReturnsSuccessWithTextAndUsage()
    {
        // Arrange
        var chatResponse = new ChatResponse(new ChatMessage(ChatRole.Assistant, "Hello!"))
        {
            FinishReason = ChatFinishReason.Stop,
            Usage = new UsageDetails
            {
                InputTokenCount = 10,
                OutputTokenCount = 5
            }
        };

        GetMock<IChatClient>()
            .Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(chatResponse);

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateAsync("Hi");

        // Assert
        result.Should().BeSuccess();
        result.Value.Text.Should().Be("Hello!");
        result.Value.FinishReason.Should().Be("stop");
        result.Value.Usage.Should().NotBeNull();
        result.Value.Usage!.InputTokens.Should().Be(10);
        result.Value.Usage.OutputTokens.Should().Be(5);
    }

    [Fact]
    public async Task GenerateAsync_WhenTextArgsProvided_MapsChatOptionsCorrectly()
    {
        // Arrange
        ChatOptions? capturedOptions = null;
        var chatResponse = new ChatResponse(new ChatMessage(ChatRole.Assistant, "Ok"));

        GetMock<IChatClient>()
            .Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(chatResponse);

        var args = new VKTextArgs
        {
            ModelId = "gpt-4o",
            Temperature = 0.7f,
            MaxTokens = 256,
            TopP = 0.9f,
            FrequencyPenalty = 0.1f,
            PresencePenalty = 0.2f,
            StopSequences = new[] { "END" }
        };

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateAsync("Prompt", args);

        // Assert
        result.Should().BeSuccess();
        capturedOptions.Should().NotBeNull();
        capturedOptions!.ModelId.Should().Be("gpt-4o");
        capturedOptions.Temperature.Should().Be(0.7f);
        capturedOptions.MaxOutputTokens.Should().Be(256);
        capturedOptions.TopP.Should().Be(0.9f);
        capturedOptions.FrequencyPenalty.Should().Be(0.1f);
        capturedOptions.PresencePenalty.Should().Be(0.2f);
        capturedOptions.StopSequences.Should().Equal("END");
    }

    [Fact]
    public async Task GenerateAsync_WhenClientThrows_ReturnsFailureResult()
    {
        // Arrange
        GetMock<IChatClient>()
            .Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Chat failed"));

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateAsync("Hi");

        // Assert
        result.Should().BeFailure();
    }

    [Fact]
    public async Task GenerateStreamingAsync_WhenValidUpdates_YieldsNonEmptyChunks()
    {
        // Arrange
        GetMock<IChatClient>()
            .Setup(c => c.GetStreamingResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(ToAsyncEnumerable(
                new ChatResponseUpdate(ChatRole.Assistant, "Hello "),
                new ChatResponseUpdate(ChatRole.Assistant, ""),
                new ChatResponseUpdate(ChatRole.Assistant, "World")));

        var sut = CreateSut();
        var results = new List<VKResult<VKTextResponse>>();

        // Act
        await foreach (var item in sut.GenerateStreamingAsync("Hi"))
        {
            results.Add(item);
        }

        // Assert
        results.Should().HaveCount(2);
        results[0].Should().BeSuccess();
        results[0].Value.Text.Should().Be("Hello ");
        results[1].Should().BeSuccess();
        results[1].Value.Text.Should().Be("World");
    }

    [Fact]
    public async Task GenerateStreamingAsync_WhenClientThrowsOnInit_YieldsFailureResult()
    {
        // Arrange
        GetMock<IChatClient>()
            .Setup(c => c.GetStreamingResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions>(),
                It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("Stream init failed"));

        var sut = CreateSut();
        var results = new List<VKResult<VKTextResponse>>();

        // Act
        await foreach (var item in sut.GenerateStreamingAsync("Hi"))
        {
            results.Add(item);
        }

        // Assert
        results.Should().ContainSingle();
        results[0].Should().BeFailure();
    }

    private static async IAsyncEnumerable<T> ToAsyncEnumerable<T>(params T[] items)
    {
        foreach (var item in items)
        {
            yield return item;
        }
        await Task.CompletedTask;
    }
}
