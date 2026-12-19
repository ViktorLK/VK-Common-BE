using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;
using VK.Blocks.AI.Audio.Speech.Internal;
using VK.Blocks.AI.Audio.Transcription.Internal;
using VK.Blocks.AI.Chat.Internal;
using VK.Blocks.AI.ImageGeneration.Internal;
using VK.Blocks.AI.Text.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Chat.Internal;

public sealed class NoOpEnginesTests : VKUnitTestBase
{
    private static NoOpChatEngine CreateSut() => new();

    private static NoOpSpeechEngine CreateSpeechSut() => new();

    private static NoOpTranscriptionEngine CreateTranscriptionSut() => new();

    private static NoOpImageGenerationEngine CreateImageGenerationSut() => new();

    private static NoOpTextEngine CreateTextSut() => new();

    [Fact]
    public async Task NoOpChatEngine_SendAsync_ReturnsNotImplementedFailure()
    {
        // Arrange
        var sut = CreateSut();
        IReadOnlyList<VKChatMessage> messages = [VKChatMessage.FromText(VKChatRole.User, "Hello")];

        // Act
        var result = await sut.SendAsync(messages);

        // Assert
        result.Should().BeFailure(VKChatErrors.NotImplemented);
    }

    [Fact]
    public async Task NoOpChatEngine_SendStreamingAsync_YieldsNotImplementedFailure()
    {
        // Arrange
        var sut = CreateSut();
        IReadOnlyList<VKChatMessage> messages = [VKChatMessage.FromText(VKChatRole.User, "Hello")];
        var results = new List<VKResult<VKChatStreamingResponse>>();

        // Act
        await foreach (var item in sut.SendStreamingAsync(messages))
        {
            results.Add(item);
        }

        // Assert
        results.Should().ContainSingle();
        results[0].Should().BeFailure(VKChatErrors.NotImplemented);
    }

    [Fact]
    public async Task NoOpSpeechEngine_GenerateSpeechAsync_ReturnsEmptyStreamWithCharacterCount()
    {
        // Arrange
        var sut = CreateSpeechSut();
        const string input = "Hello";

        // Act
        var result = await sut.GenerateSpeechAsync(input);

        // Assert
        result.Should().BeSuccess();
        result.Value.Stream.Should().BeSameAs(Stream.Null);
        result.Value.CharacterCount.Should().Be(input.Length);
    }

    [Fact]
    public async Task NoOpSpeechEngine_StreamSpeechAsync_YieldsEmptyByteArraySuccess()
    {
        // Arrange
        var sut = CreateSpeechSut();
        var results = new List<VKResult<byte[]>>();

        // Act
        await foreach (var chunk in sut.StreamSpeechAsync("Hello"))
        {
            results.Add(chunk);
        }

        // Assert
        results.Should().ContainSingle();
        results[0].Should().BeSuccess();
        results[0].Value.Should().BeEmpty();
    }

    [Fact]
    public async Task NoOpSpeechEngine_GetVoicesAsync_ReturnsNoOpVoice()
    {
        // Arrange
        var sut = CreateSpeechSut();

        // Act
        var result = await sut.GetVoicesAsync();

        // Assert
        result.Should().BeSuccess();
        result.Value.Should().ContainSingle();
        result.Value[0].Id.Should().Be("noop-voice");
        result.Value[0].Name.Should().Be("No-Op Voice");
        result.Value[0].Locale.Should().Be("en-US");
    }

    [Fact]
    public async Task NoOpTranscriptionEngine_TranscribeAsync_ReturnsEmptyStringSuccess()
    {
        // Arrange
        var sut = CreateTranscriptionSut();

        // Act
        var result = await sut.TranscribeAsync(Stream.Null);

        // Assert
        result.Should().BeSuccessWithValue(string.Empty);
    }

    [Fact]
    public async Task NoOpTranscriptionEngine_TranscribeDetailedAsync_ReturnsEmptyResultSuccess()
    {
        // Arrange
        var sut = CreateTranscriptionSut();

        // Act
        var result = await sut.TranscribeDetailedAsync(Stream.Null);

        // Assert
        result.Should().BeSuccess();
        result.Value.Text.Should().BeEmpty();
        result.Value.Duration.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public async Task NoOpImageGenerationEngine_GenerateAsync_ReturnsFeatureDisabledFailure()
    {
        // Arrange
        var sut = CreateImageGenerationSut();

        // Act
        var result = await sut.GenerateAsync("A mountain sunrise");

        // Assert
        result.Should().BeFailure("AI.ImageGeneration.FeatureDisabled");
    }

    [Fact]
    public async Task NoOpTextEngine_GenerateAsync_ReturnsFeatureDisabledFailure()
    {
        // Arrange
        var sut = CreateTextSut();

        // Act
        var result = await sut.GenerateAsync("Write a haiku");

        // Assert
        result.Should().BeFailure(VKTextErrors.FeatureDisabled);
    }

    [Fact]
    public async Task NoOpTextEngine_GenerateStreamingAsync_YieldsFeatureDisabledFailure()
    {
        // Arrange
        var sut = CreateTextSut();
        var results = new List<VKResult<VKTextResponse>>();

        // Act
        await foreach (var item in sut.GenerateStreamingAsync("Write a haiku"))
        {
            results.Add(item);
        }

        // Assert
        results.Should().ContainSingle();
        results[0].Should().BeFailure(VKTextErrors.FeatureDisabled);
    }
}
