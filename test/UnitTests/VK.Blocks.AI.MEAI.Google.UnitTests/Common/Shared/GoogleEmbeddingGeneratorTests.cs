using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using VK.Blocks.AI.MEAI.Google.Common.Shared;

namespace VK.Blocks.AI.MEAI.Google.UnitTests.Common.Shared;

[Trait("Category", "Unit")]
public sealed class GoogleEmbeddingGeneratorTests
{
    [Fact]
    public async Task GenerateAsync_SingleInput_CallsEmbedContentAndReturnsEmbedding()
    {
        string? capturedUrl = null;
        string? capturedApiKey = null;
        string? capturedBody = null;

        using var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedUrl = req.RequestUri?.AbsoluteUri;
            capturedApiKey = req.Headers.TryGetValues("x-goog-api-key", out var vals) ? vals.FirstOrDefault() : null;
            capturedBody = await req.Content!.ReadAsStringAsync(ct).ConfigureAwait(false);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"embedding":{"values":[0.25,0.5,0.75]}}""", Encoding.UTF8, "application/json")
            };
        });
        using var httpClient = new HttpClient(handler);
        using var generator = new GoogleEmbeddingGenerator(httpClient, "test-key", "models/gemini-embedding-001", "https://google.test/v1beta/");

        var result = await generator.GenerateAsync(
            ["hello world"],
            new EmbeddingGenerationOptions { Dimensions = 3 });

        result.Should().ContainSingle();
        result[0].ModelId.Should().Be("gemini-embedding-001");
        result[0].Vector.ToArray().Should().Equal(0.25f, 0.5f, 0.75f);

        capturedUrl.Should().Be("https://google.test/v1beta/models/gemini-embedding-001:embedContent");
        capturedApiKey.Should().Be("test-key");

        using var doc = JsonDocument.Parse(capturedBody!);
        doc.RootElement.GetProperty("model").GetString().Should().Be("models/gemini-embedding-001");
        doc.RootElement.GetProperty("outputDimensionality").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task GenerateAsync_MultipleInputs_CallsBatchEmbedContents()
    {
        string? capturedUrl = null;
        using var handler = new StubHttpMessageHandler((req, _) =>
        {
            capturedUrl = req.RequestUri?.AbsoluteUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"embeddings":[{"values":[1.0,0.0]},{"values":[0.0,1.0]}]}""", Encoding.UTF8, "application/json")
            });
        });
        using var httpClient = new HttpClient(handler);
        using var generator = new GoogleEmbeddingGenerator(httpClient, "test-key", "gemini-embedding-001", "https://google.test");

        var result = await generator.GenerateAsync(["first", "second"]);

        capturedUrl.Should().Be("https://google.test/v1beta/models/gemini-embedding-001:batchEmbedContents");
        result.Should().HaveCount(2);
        result[0].Vector.ToArray().Should().Equal(1.0f, 0.0f);
        result[1].Vector.ToArray().Should().Equal(0.0f, 1.0f);
    }

    [Fact]
    public async Task GenerateAsync_EmptyInput_ReturnsEmptyWithoutHttpCall()
    {
        var called = false;
        using var handler = new StubHttpMessageHandler((_, _) =>
        {
            called = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        using var httpClient = new HttpClient(handler);
        using var generator = new GoogleEmbeddingGenerator(httpClient, "test-key", "gemini-embedding-001");

        var result = await generator.GenerateAsync([]);

        result.Should().BeEmpty();
        called.Should().BeFalse();
    }

    [Fact]
    public async Task GenerateAsync_MissingApiKey_ThrowsUnauthorizedAccessException()
    {
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using var httpClient = new HttpClient(handler);
        using var generator = new GoogleEmbeddingGenerator(httpClient, string.Empty, "gemini-embedding-001");

        var act = () => generator.GenerateAsync(["hello"]);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task GenerateAsync_HttpFailure_ThrowsGoogleEmbeddingHttpExceptionWithRetryHeaders()
    {
        using var handler = new StubHttpMessageHandler((_, _) =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent("""{"error":"rate limited"}""", Encoding.UTF8, "application/json")
            };
            resp.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(15));
            resp.Headers.TryAddWithoutValidation("retry-after-ms", "15000");
            return Task.FromResult(resp);
        });
        using var httpClient = new HttpClient(handler);
        using var generator = new GoogleEmbeddingGenerator(httpClient, "test-key", "gemini-embedding-001");

        var act = () => generator.GenerateAsync(["hello"]);

        var ex = (await act.Should().ThrowAsync<GoogleEmbeddingHttpException>()).Which;
        ex.StatusCode.Should().Be(429);
        ex.RetryAfterHeader?.Delta.Should().Be(TimeSpan.FromSeconds(15));
        ex.RetryAfterMsHeader.Should().Be("15000");
    }

    [Fact]
    public void GetService_ReturnsEmbeddingGeneratorMetadataAndSelf()
    {
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using var httpClient = new HttpClient(handler);
        using var generator = new GoogleEmbeddingGenerator(httpClient, "test-key", "gemini-embedding-001");

        var metadata = generator.GetService(typeof(EmbeddingGeneratorMetadata)) as EmbeddingGeneratorMetadata;
        metadata.Should().NotBeNull();
        metadata!.ProviderName.Should().Be("Google");
        metadata.DefaultModelId.Should().Be("gemini-embedding-001");
        generator.GetService(typeof(GoogleEmbeddingGenerator)).Should().BeSameAs(generator);
        generator.GetService(typeof(GoogleEmbeddingGenerator), "keyed").Should().BeNull();
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request, cancellationToken);
    }
}
