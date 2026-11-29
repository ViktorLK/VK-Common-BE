#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Mscc.GenerativeAI;
using Mscc.GenerativeAI.Microsoft;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Google.Common.Shared;

internal sealed class GoogleProviderAdapter : IVKMEAIProviderAdapter
{
    public VKAIProviderType Provider => VKAIProviderType.Google;

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of the inner GeminiChatClient is transferred to GoogleNoRetryChatClient.")]
    public IChatClient CreateChatClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var modelId = options.ChatModelId ?? "gemini-2.5-flash";
        var cleanModel = modelId.Replace("models/", "", StringComparison.OrdinalIgnoreCase);
        var googleAi = CreateGoogleClient(options, httpClient);
        return new GoogleNoRetryChatClient(new GeminiChatClient(googleAi.GenerativeModel(cleanModel)));
    }

    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var modelId = options.EmbeddingModelId ?? "text-embedding-004";
        var cleanModel = modelId.Replace("models/", "", StringComparison.OrdinalIgnoreCase);
        var googleAi = CreateGoogleClient(options, httpClient);
        return new GeminiEmbeddingGenerator(googleAi.GenerativeModel(cleanModel));
    }

    public ITextToSpeechClient CreateTextToSpeechClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => throw new NotSupportedException($"Provider '{Provider}' is not supported for text-to-speech.");

    public ISpeechToTextClient CreateSpeechToTextClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var cleanModel = (options.TranscriptionModelId ?? options.ChatModelId ?? "gemini-2.5-flash")
            .Replace("models/", "", StringComparison.OrdinalIgnoreCase);
        var googleAi = CreateGoogleClient(options, httpClient);
        return googleAi.GenerativeModel(cleanModel).AsISpeechToTextClient();
    }

    public IImageGenerator CreateImageGenerator(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => throw new NotSupportedException("Google image generation is not yet supported via Microsoft.Extensions.AI. Use OpenAI or AzureOpenAI.");

    public int? TryExtractHttpStatusCode(Exception exception) => exception switch
    {
        Mscc.GenerativeAI.Types.GeminiApiTimeoutException geminiTimeoutEx when geminiTimeoutEx.Response is not null => (int)geminiTimeoutEx.Response.StatusCode,
        Mscc.GenerativeAI.Types.GeminiApiException geminiEx when geminiEx.Response is not null => (int)geminiEx.Response.StatusCode,
        _ => null
    };

    public TimeSpan? TryExtractRetryAfter(Exception exception, TimeProvider timeProvider) => exception switch
    {
        Mscc.GenerativeAI.Types.GeminiApiTimeoutException geminiTimeoutEx => ExtractRetryAfter(geminiTimeoutEx.Response?.Headers, timeProvider),
        Mscc.GenerativeAI.Types.GeminiApiException geminiEx => ExtractRetryAfter(geminiEx.Response?.Headers, timeProvider),
        _ => null
    };

    public VKError? TryMapException(Exception exception, TimeProvider timeProvider)
    {
        if (exception is Mscc.GenerativeAI.Types.GeminiApiTimeoutException)
        {
            return VKAIErrors.Timeout;
        }

        if (exception is not Mscc.GenerativeAI.Types.GeminiApiException geminiEx)
        {
            return null;
        }

        if (geminiEx.Response is not { } response)
        {
            return VKAIErrors.ProviderError;
        }

        return (int)response.StatusCode switch
        {
            (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden => VKAIErrors.AuthenticationFailed,
            (int)HttpStatusCode.TooManyRequests => VKAIErrors.RateLimited(ExtractRetryAfter(response.Headers, timeProvider)),
            (int)HttpStatusCode.RequestTimeout => VKAIErrors.Timeout,
            (int)HttpStatusCode.NotFound => VKAIErrors.InvalidModel,
            (int)HttpStatusCode.BadRequest => VKAIErrors.InvalidRequest(geminiEx.Message),
            >= (int)HttpStatusCode.InternalServerError => VKAIErrors.ServiceUnavailable,
            _ => VKAIErrors.ProviderError
        };
    }

    private static GoogleAI CreateGoogleClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        var apiKey = options.ApiKey?.Reveal() ?? string.Empty;

        // [MEA-06] Mscc.GenerativeAI BaseModel.SendAsync executes a 1-based retry loop (`index <= retry.Maximum`);
        // Maximum = 1 with an empty StatusCodes list runs at most 1 HTTP attempt with zero SDK-internal retries.
        var requestOptions = new Mscc.GenerativeAI.Types.RequestOptions
        {
            Retry = new Mscc.GenerativeAI.Types.Retry
            {
                Maximum = 1,
                StatusCodes = []
            },
            Timeout = TimeSpan.Zero
        };

        return new GoogleAI(
            apiKey: apiKey,
            httpClientFactory: new ResilientHttpClientFactory(httpClient),
            requestOptions: requestOptions);
    }

    private static TimeSpan? ExtractRetryAfter(HttpResponseHeaders? headers, TimeProvider timeProvider)
    {
        if (headers is null)
        {
            return null;
        }

        if (headers.RetryAfter is { } retryAfter)
        {
            if (retryAfter.Delta is { } delta && delta > TimeSpan.Zero)
            {
                return delta;
            }

            if (retryAfter.Date is { } date)
            {
                TimeSpan diff = date - timeProvider.GetUtcNow();
                if (diff > TimeSpan.Zero)
                {
                    return diff;
                }
            }
        }

        if (headers.TryGetValues("retry-after-ms", out var msValues))
        {
            foreach (string rawMs in msValues)
            {
                if (!string.IsNullOrWhiteSpace(rawMs) &&
                    double.TryParse(rawMs, NumberStyles.Float, CultureInfo.InvariantCulture, out double ms) &&
                    double.IsFinite(ms) &&
                    ms > 0)
                {
                    return TimeSpan.FromMilliseconds(ms);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Ensures <see cref="GeminiChatClient"/> does not re-enable <c>Mscc.GenerativeAI</c> internal retries
    /// when <see cref="ChatOptions.AdditionalProperties"/> is non-empty (which causes
    /// <c>AbstractionMapper.ToGeminiGenerateContentRequestOptions</c> to construct a fresh default
    /// <see cref="Mscc.GenerativeAI.Types.Retry"/>).
    /// </summary>
    private sealed class GoogleNoRetryChatClient(IChatClient innerClient) : DelegatingChatClient(innerClient)
    {
        public override Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
            => base.GetResponseAsync(messages, EnsureNoRetryOptions(options), cancellationToken);

        public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
            => base.GetStreamingResponseAsync(messages, EnsureNoRetryOptions(options), cancellationToken);

        private static ChatOptions? EnsureNoRetryOptions(ChatOptions? options)
        {
            if (options?.AdditionalProperties is null || options.AdditionalProperties.Count == 0)
            {
                return options;
            }

            var cloned = options.Clone();
            cloned.AdditionalProperties ??= new AdditionalPropertiesDictionary();
            if (!cloned.AdditionalProperties.ContainsKey("RetryMaximum"))
            {
                cloned.AdditionalProperties["RetryMaximum"] = 1;
            }

            if (!cloned.AdditionalProperties.ContainsKey("RetryStatusCodes"))
            {
                cloned.AdditionalProperties["RetryStatusCodes"] = Array.Empty<int>();
            }

            return cloned;
        }
    }

    private sealed class ResilientHttpClientFactory(HttpClient httpClient) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => httpClient;
    }
}
