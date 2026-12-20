#pragma warning disable MEAI001

using System.Net.Http;
using System.Net.Http.Headers;
using VK.Blocks.AI.MEAI.Google.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Google.UnitTests.Common.Shared;

[Trait("Category", "Unit")]
public sealed class GoogleProviderAdapterTests
{
    private static readonly string FakeGoogleApiKey = string.Concat("AI", "za", "TestFakeGoogleKey", new string('0', 18));
    private readonly GoogleProviderAdapter _adapter = new();

    [Fact]
    public void CreateClients_ReturnsConfiguredGoogleImplementations()
    {
        using var httpClient = new HttpClient();
        var settings = new VKAIMEAIProviderSettings
        {
            Provider = VKAIProviderType.Google,
            ApiKey = new VKSensitiveString(FakeGoogleApiKey),
            ChatModelId = "gemini-2.5-flash",
            EmbeddingModelId = "gemini-embedding-001",
            SpeechModelId = "gemini-2.5-flash-preview-tts",
            TranscriptionModelId = "gemini-2.5-flash"
        };

        using var chat = _adapter.CreateChatClient(settings, httpClient);
        using var embedding = _adapter.CreateEmbeddingGenerator(settings, httpClient);
        using var tts = _adapter.CreateTextToSpeechClient(settings, httpClient);
        using var stt = _adapter.CreateSpeechToTextClient(settings, httpClient);

        chat.Should().BeOfType<GoogleRoutingChatClient>();
        embedding.Should().BeOfType<GoogleEmbeddingGenerator>();
        tts.Should().BeOfType<GoogleTextToSpeechClient>();
        stt.Should().BeOfType<GoogleSpeechToTextClient>();
    }

    [Theory]
    [InlineData(401, "unauthorized", "AI.AuthenticationFailed")]
    [InlineData(403, "forbidden", "AI.AuthenticationFailed")]
    [InlineData(404, "model not found", "AI.InvalidModel")]
    [InlineData(408, "timeout", "AI.Timeout")]
    [InlineData(400, "context_length_exceeded", "AI.ContextWindowExceeded")]
    [InlineData(400, "bad payload", "AI.InvalidRequest")]
    [InlineData(429, "quota", "AI.QuotaExceeded")]
    [InlineData(504, "gateway timeout", "AI.OutcomeUnknown")]
    [InlineData(503, "unavailable", "AI.ServiceUnavailable")]
    public void TryMapException_GoogleAudioAndEmbeddingHttpExceptions_MapsToExpectedVKAIErrors(
        int statusCode,
        string body,
        string expectedCode)
    {
        var timeProvider = new VKFakeTimeProvider();
        var retryHeader = statusCode == 429 ? new RetryConditionHeaderValue(TimeSpan.FromSeconds(10)) : null;

        var audioEx = new GoogleAudioHttpException("text-to-speech", statusCode, retryHeader, null, body);
        var embedEx = new GoogleEmbeddingHttpException(statusCode, retryHeader, null, body);

        _adapter.TryExtractHttpStatusCode(audioEx).Should().Be(statusCode);
        _adapter.TryExtractHttpStatusCode(embedEx).Should().Be(statusCode);

        var mappedAudio = _adapter.TryMapException(audioEx, timeProvider);
        var mappedEmbed = _adapter.TryMapException(embedEx, timeProvider);

        mappedAudio.Should().NotBeNull();
        mappedAudio!.Code.Should().Be(expectedCode);
        mappedEmbed.Should().NotBeNull();
        mappedEmbed!.Code.Should().Be(expectedCode);

        if (statusCode == 429)
        {
            _adapter.TryExtractRetryAfter(audioEx, timeProvider).Should().Be(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public void TryExtractRetryAfter_SupportsRetryAfterMsHeader()
    {
        var timeProvider = new VKFakeTimeProvider();
        var ex = new GoogleAudioHttpException("speech-to-text", 429, null, "2500", "rate limited");

        _adapter.TryExtractRetryAfter(ex, timeProvider).Should().Be(TimeSpan.FromMilliseconds(2500));
    }

    [Fact]
    public void TranslateResponseSchema_DelegatesToGoogleSchemaSanitizer()
    {
        var result = _adapter.TranslateResponseSchema("""{"$schema":"x","type":"object"}""");

        result.Should().NotBeNull();
        result.Should().NotContain("$schema");
    }
}
