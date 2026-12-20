#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VK.Blocks.AI.MEAI.Audio.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Audio.Internal;

public sealed class DefaultTranscriptionEngineTests : VKUnitTestBase
{
    private DefaultTranscriptionEngine CreateSut(
        VKTranscriptionOptions? transcriptionOptions = null)
        => new(
            GetMockObject<ISpeechToTextClient>(),
            new ServiceCollection().BuildServiceProvider(),
            transcriptionOptions);

    [Fact]
    public async Task TranscribeAsync_WhenValidAudio_ReturnsSuccessWithText()
    {
        // Arrange
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        GetMock<ISpeechToTextClient>()
            .Setup(c => c.GetTextAsync(
                stream,
                It.IsAny<SpeechToTextOptions>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SpeechToTextResponse("Transcribed text"));

        var sut = CreateSut();

        // Act
        var result = await sut.TranscribeAsync(stream);

        // Assert
        result.Should().BeSuccess();
        result.Value.Should().Be("Transcribed text");
    }

    [Fact]
    public async Task TranscribeAsync_WhenOptionsAndArgsProvided_ArgsOverrideDefaultsAndForwardAudioFlags()
    {
        // Arrange
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        SpeechToTextOptions? capturedOptions = null;
        var defaultOptions = new VKTranscriptionOptions
        {
            Language = "en",
            ModelId = "whisper-1",
            Temperature = 0.2f,
            ResponseFormat = "json"
        };

        GetMock<ISpeechToTextClient>()
            .Setup(c => c.GetTextAsync(
                stream,
                It.IsAny<SpeechToTextOptions>(),
                It.IsAny<CancellationToken>()))
            .Callback<Stream, SpeechToTextOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(new SpeechToTextResponse("Bonjour"));

        var args = new VKTranscriptionArgs
        {
            Language = "fr",
            Temperature = 0.5f,
            EnableTimestamps = true,
            EnableDiarization = true,
            Translate = true,
            ResponseFormat = "verbose_json"
        };

        var sut = CreateSut(defaultOptions);

        // Act
        var result = await sut.TranscribeAsync(stream, args);

        // Assert
        result.Should().BeSuccess();
        capturedOptions.Should().NotBeNull();
        capturedOptions!.SpeechLanguage.Should().Be("fr");
        capturedOptions.ModelId.Should().Be("whisper-1");
        capturedOptions.AdditionalProperties!["temperature"].Should().Be(0.5f);
        capturedOptions.AdditionalProperties!["enable_timestamps"].Should().Be(true);
        capturedOptions.AdditionalProperties!["enable_diarization"].Should().Be(true);
        capturedOptions.AdditionalProperties!["translate"].Should().Be(true);
        capturedOptions.AdditionalProperties!["response_format"].Should().Be("verbose_json");
    }

    [Fact]
    public async Task TranscribeAsync_WhenClientThrows_ReturnsFailureResult()
    {
        // Arrange
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        GetMock<ISpeechToTextClient>()
            .Setup(c => c.GetTextAsync(
                It.IsAny<Stream>(),
                It.IsAny<SpeechToTextOptions>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("STT failed"));

        var sut = CreateSut();

        // Act
        var result = await sut.TranscribeAsync(stream);

        // Assert
        result.Should().BeFailure();
    }

    [Fact]
    public async Task TranscribeDetailedAsync_WhenValidAudio_ReturnsSuccessWithDetailedResultAndMetadata()
    {
        // Arrange
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var response = new SpeechToTextResponse("Detailed text")
        {
            StartTime = TimeSpan.Zero,
            EndTime = TimeSpan.FromSeconds(4.5),
            AdditionalProperties = new AdditionalPropertiesDictionary
            {
                ["language"] = "ja",
                ["segments"] = new List<VKTranscriptionSegment>
                {
                    new() { Start = TimeSpan.Zero, End = TimeSpan.FromSeconds(4.5), Text = "Detailed text", Confidence = 0.95f }
                }
            }
        };

        GetMock<ISpeechToTextClient>()
            .Setup(c => c.GetTextAsync(
                stream,
                It.IsAny<SpeechToTextOptions>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        var sut = CreateSut();

        // Act
        var result = await sut.TranscribeDetailedAsync(stream);

        // Assert
        result.Should().BeSuccess();
        result.Value.Text.Should().Be("Detailed text");
        result.Value.Language.Should().Be("ja");
        result.Value.Duration.Should().Be(TimeSpan.FromSeconds(4.5));
        result.Value.Segments.Should().ContainSingle();
        result.Value.Segments[0].Text.Should().Be("Detailed text");
    }

    [Fact]
    public async Task TranscribeDetailedAsync_WhenClientThrows_ReturnsFailureResult()
    {
        // Arrange
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        GetMock<ISpeechToTextClient>()
            .Setup(c => c.GetTextAsync(
                It.IsAny<Stream>(),
                It.IsAny<SpeechToTextOptions>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("STT failed"));

        var sut = CreateSut();

        // Act
        var result = await sut.TranscribeDetailedAsync(stream);

        // Assert
        result.Should().BeFailure();
    }
}
