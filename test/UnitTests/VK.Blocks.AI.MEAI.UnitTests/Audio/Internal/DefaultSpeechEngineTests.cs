#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.AI.MEAI.Audio.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Audio.Internal;

public sealed class DefaultSpeechEngineTests : VKUnitTestBase
{
    private DefaultSpeechEngine CreateSut(
        VKSpeechOptions? speechOptions = null)
        => new(
            GetMockObject<ITextToSpeechClient>(),
            new ServiceCollection().BuildServiceProvider(),
            speechOptions,
            NullLogger<DefaultSpeechEngine>.Instance);

    [Fact]
    public async Task GenerateSpeechAsync_WhenValidText_ReturnsSuccessWithAudioStream()
    {
        // Arrange
        var audioBytes = new byte[] { 1, 2, 3, 4 };
        var response = new TextToSpeechResponse([new DataContent(audioBytes, "audio/mp3")])
        {
            ModelId = "tts-1",
            ResponseId = "resp-1"
        };

        GetMock<ITextToSpeechClient>()
            .Setup(c => c.GetAudioAsync(
                "Hello world",
                It.IsAny<TextToSpeechOptions>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateSpeechAsync("Hello world");

        // Assert
        result.Should().BeSuccess();
        result.Value.CharacterCount.Should().Be(11);
        result.Value.Stream.Should().NotBeSameAs(Stream.Null);
        result.Value.Metadata["ModelId"].Should().Be("tts-1");
        result.Value.Metadata["ResponseId"].Should().Be("resp-1");
    }

    [Fact]
    public async Task GenerateSpeechAsync_WhenOptionsAndArgsProvided_ArgsOverrideDefaultOptionsIncludingStyle()
    {
        // Arrange
        TextToSpeechOptions? capturedOptions = null;
        var defaultOptions = new VKSpeechOptions
        {
            Voice = "alloy",
            Speed = 1.0f,
            Pitch = 0.0f,
            ModelId = "tts-1",
            AudioFormat = "mp3",
            Style = "calm"
        };

        GetMock<ITextToSpeechClient>()
            .Setup(c => c.GetAudioAsync(
                "Test",
                It.IsAny<TextToSpeechOptions>(),
                It.IsAny<CancellationToken>()))
            .Callback<string, TextToSpeechOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(new TextToSpeechResponse([new DataContent(new byte[] { 1, 2 }, "audio/mp3")]));

        var args = new VKSpeechArgs
        {
            Voice = "nova",
            Speed = 1.25f,
            Style = "cheerful"
        };

        var sut = CreateSut(defaultOptions);

        // Act
        var result = await sut.GenerateSpeechAsync("Test", args);

        // Assert
        result.Should().BeSuccess();
        capturedOptions.Should().NotBeNull();
        capturedOptions!.VoiceId.Should().Be("nova");
        capturedOptions.Speed.Should().Be(1.25f);
        capturedOptions.Pitch.Should().Be(0.0f);
        capturedOptions.ModelId.Should().Be("tts-1");
        capturedOptions.AdditionalProperties!["format"].Should().Be("mp3");
        capturedOptions.AdditionalProperties!["style"].Should().Be("cheerful");
    }

    [Fact]
    public async Task GenerateSpeechAsync_WhenClientThrows_ReturnsFailureResult()
    {
        // Arrange
        GetMock<ITextToSpeechClient>()
            .Setup(c => c.GetAudioAsync(
                It.IsAny<string>(),
                It.IsAny<TextToSpeechOptions>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("TTS failed"));

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateSpeechAsync("Hello");

        // Assert
        result.Should().BeFailure();
    }

    [Fact]
    public async Task StreamSpeechAsync_WhenValidUpdates_YieldsSuccessChunksAndForwardsStyle()
    {
        // Arrange
        TextToSpeechOptions? capturedOptions = null;
        var chunk1 = new byte[] { 10, 20 };
        var chunk2 = new byte[] { 30, 40 };

        GetMock<ITextToSpeechClient>()
            .Setup(c => c.GetStreamingAudioAsync(
                "Stream me",
                It.IsAny<TextToSpeechOptions>(),
                It.IsAny<CancellationToken>()))
            .Callback<string, TextToSpeechOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .Returns(ToAsyncEnumerable(
                new TextToSpeechResponseUpdate([new DataContent(chunk1, "audio/mp3")]),
                new TextToSpeechResponseUpdate([new DataContent(chunk2, "audio/mp3")])));

        var sut = CreateSut(new VKSpeechOptions { Style = "news" });
        var results = new List<VKResult<byte[]>>();

        // Act
        await foreach (var item in sut.StreamSpeechAsync("Stream me"))
        {
            results.Add(item);
        }

        // Assert
        results.Should().HaveCount(2);
        results[0].Should().BeSuccess();
        results[0].Value.Should().Equal(chunk1);
        results[1].Should().BeSuccess();
        results[1].Value.Should().Equal(chunk2);
        capturedOptions.Should().NotBeNull();
        capturedOptions!.AdditionalProperties!["style"].Should().Be("news");
    }

    [Fact]
    public async Task StreamSpeechAsync_WhenClientThrowsOnInit_YieldsFailureResult()
    {
        // Arrange
        GetMock<ITextToSpeechClient>()
            .Setup(c => c.GetStreamingAudioAsync(
                It.IsAny<string>(),
                It.IsAny<TextToSpeechOptions>(),
                It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("Stream init failed"));

        var sut = CreateSut();
        var results = new List<VKResult<byte[]>>();

        // Act
        await foreach (var item in sut.StreamSpeechAsync("Hello"))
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
