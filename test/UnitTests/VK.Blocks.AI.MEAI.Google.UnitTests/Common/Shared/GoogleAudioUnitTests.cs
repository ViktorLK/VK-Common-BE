#pragma warning disable MEAI001

using System.Buffers.Binary;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using VK.Blocks.AI.MEAI.Google.Common.Shared;

namespace VK.Blocks.AI.MEAI.Google.UnitTests.Common.Shared;

[Trait("Category", "Unit")]
public sealed class GoogleAudioUnitTests
{
    [Fact]
    public void WrapPcmAsWav_ProducesValid44ByteRiffHeaderAndPayload()
    {
        var pcm = new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05, 0x06 };

        var wav = GoogleAudioHelpers.WrapPcmAsWav(pcm, sampleRate: 24000, channels: 1, bitsPerSample: 16);

        wav.Length.Should().Be(44 + pcm.Length);
        Encoding.ASCII.GetString(wav, 0, 4).Should().Be("RIFF");
        BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4, 4)).Should().Be(36 + pcm.Length);
        Encoding.ASCII.GetString(wav, 8, 4).Should().Be("WAVE");
        Encoding.ASCII.GetString(wav, 12, 4).Should().Be("fmt ");
        BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(16, 4)).Should().Be(16);
        BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20, 2)).Should().Be(1);
        BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22, 2)).Should().Be(1);
        BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24, 4)).Should().Be(24000);
        BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(28, 4)).Should().Be(48000);
        BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(32, 2)).Should().Be(2);
        BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34, 2)).Should().Be(16);
        Encoding.ASCII.GetString(wav, 36, 4).Should().Be("data");
        BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40, 4)).Should().Be(pcm.Length);
        wav[44..].Should().Equal(pcm);
    }

    [Theory]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46 }, null, "audio/wav")]
    [InlineData(new byte[] { 0x49, 0x44, 0x33, 0x04 }, null, "audio/mp3")]
    [InlineData(new byte[] { 0xFF, 0xFB, 0x90, 0x00 }, null, "audio/mp3")]
    [InlineData(new byte[] { 0x4F, 0x67, 0x67, 0x53 }, null, "audio/ogg")]
    [InlineData(new byte[] { 0x66, 0x4C, 0x61, 0x43 }, null, "audio/flac")]
    [InlineData(new byte[] { 0x00, 0x01, 0x02, 0x03 }, "audio/webm", "audio/webm")]
    [InlineData(new byte[] { 0x00, 0x01, 0x02, 0x03 }, null, "audio/wav")]
    public void DetectAudioMimeType_DetectsMagicBytesOrHonorsExplicitMime(byte[] bytes, string? explicitMime, string expected)
    {
        GoogleAudioHelpers.DetectAudioMimeType(bytes, explicitMime).Should().Be(expected);
    }

    [Theory]
    [InlineData("audio/L16;codec=pcm;rate=24000", true, 24000)]
    [InlineData("audio/pcm;rate=16000", true, 16000)]
    [InlineData("audio/wav", false, 24000)]
    [InlineData(null, true, 24000)]
    public void PcmMimeHelpers_ClassifyAndParseSampleRate(string? mime, bool expectedRawPcm, int expectedRate)
    {
        GoogleAudioHelpers.IsRawPcmMimeType(mime).Should().Be(expectedRawPcm);
        GoogleAudioHelpers.ParsePcmSampleRate(mime).Should().Be(expectedRate);
    }

    [Fact]
    public async Task GoogleSpeechToTextClient_MissingApiKey_ThrowsUnauthorizedAccessException()
    {
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using var httpClient = new HttpClient(handler);
        using var client = new GoogleSpeechToTextClient(httpClient, string.Empty, "gemini-2.5-flash");

        using var ms = new MemoryStream([1, 2, 3, 4]);
        var act = () => client.GetTextAsync(ms);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task GoogleSpeechToTextClient_DetailedNonJsonFallback_ReturnsTrimmedPlainText()
    {
        var geminiPayload = JsonSerializer.Serialize(new
        {
            candidates = new[]
            {
                new { content = new { parts = new[] { new { text = "Plain fallback transcript." } } } }
            }
        });

        using var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(geminiPayload, Encoding.UTF8, "application/json")
            }));
        using var httpClient = new HttpClient(handler);
        using var client = new GoogleSpeechToTextClient(httpClient, "test-key", "gemini-2.5-flash");

        using var ms = new MemoryStream([0x52, 0x49, 0x46, 0x46]);
        var response = await client.GetTextAsync(
            ms,
            new SpeechToTextOptions
            {
                AdditionalProperties = new AdditionalPropertiesDictionary { ["enable_timestamps"] = true }
            });

        response.Text.Should().Be("Plain fallback transcript.");
    }

    [Fact]
    public async Task GoogleTextToSpeechClient_WhenRawPcmRequested_ReturnsUnwrappedPcmBytes()
    {
        var rawPcm = new byte[] { 0xAA, 0xBB, 0xCC, 0xDD };
        var geminiPayload = JsonSerializer.Serialize(new
        {
            candidates = new[]
            {
                new
                {
                    content = new
                    {
                        parts = new[]
                        {
                            new
                            {
                                inlineData = new
                                {
                                    mimeType = "audio/L16;codec=pcm;rate=24000",
                                    data = Convert.ToBase64String(rawPcm)
                                }
                            }
                        }
                    }
                }
            }
        });

        using var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(geminiPayload, Encoding.UTF8, "application/json")
            }));
        using var httpClient = new HttpClient(handler);
        using var client = new GoogleTextToSpeechClient(httpClient, "test-key", "gemini-2.5-flash-preview-tts");

        var response = await client.GetAudioAsync(
            "Raw PCM test",
            new TextToSpeechOptions
            {
                AdditionalProperties = new AdditionalPropertiesDictionary { ["format"] = "pcm" }
            });

        var dataContent = response.Contents.OfType<DataContent>().Should().ContainSingle().Subject;
        dataContent.MediaType.Should().Be("audio/L16;codec=pcm;rate=24000");
        dataContent.Data.ToArray().Should().Equal(rawPcm);
    }

    [Fact]
    public void AudioClients_GetService_ReturnsMetadataAndSelf()
    {
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using var httpClient = new HttpClient(handler);
        using var stt = new GoogleSpeechToTextClient(httpClient, "test-key", "gemini-2.5-flash");
        using var tts = new GoogleTextToSpeechClient(httpClient, "test-key", "gemini-2.5-flash-preview-tts");

        (stt.GetService(typeof(SpeechToTextClientMetadata)) as SpeechToTextClientMetadata)!.DefaultModelId.Should().Be("gemini-2.5-flash");
        (tts.GetService(typeof(TextToSpeechClientMetadata)) as TextToSpeechClientMetadata)!.DefaultModelId.Should().Be("gemini-2.5-flash-preview-tts");
        stt.GetService(typeof(GoogleSpeechToTextClient)).Should().BeSameAs(stt);
        tts.GetService(typeof(GoogleTextToSpeechClient)).Should().BeSameAs(tts);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request, cancellationToken);
    }
}
