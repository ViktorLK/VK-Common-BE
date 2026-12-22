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
        Justification = "Ownership of the inner GeminiChatClient is transferred to GoogleRoutingChatClient.")]
    public IChatClient CreateChatClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var modelId = options.ChatModelId ?? "gemini-2.5-flash";
        var cleanModel = modelId.Replace("models/", "", StringComparison.OrdinalIgnoreCase);
        var googleAi = CreateGoogleClient(options, httpClient);
        var model = googleAi.GenerativeModel(cleanModel);
        model.UseServerSentEventsFormat = true;
        return new GoogleRoutingChatClient(googleAi, cleanModel, new GeminiChatClient(model));
    }

    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var modelId = options.EmbeddingModelId ?? "gemini-embedding-001";
        var apiKey = options.ApiKey?.Reveal() ?? string.Empty;
        return new GoogleEmbeddingGenerator(httpClient, apiKey, modelId, options.Endpoint);
    }

    public ITextToSpeechClient CreateTextToSpeechClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var modelId = options.SpeechModelId ?? GoogleAudioHelpers.DefaultTtsModelId;
        var apiKey = options.ApiKey?.Reveal() ?? string.Empty;
        return new GoogleTextToSpeechClient(httpClient, apiKey, modelId, options.Endpoint);
    }

    public ISpeechToTextClient CreateSpeechToTextClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var modelId = options.TranscriptionModelId ?? options.ChatModelId ?? GoogleAudioHelpers.DefaultSttModelId;
        var apiKey = options.ApiKey?.Reveal() ?? string.Empty;
        return new GoogleSpeechToTextClient(httpClient, apiKey, modelId, options.Endpoint);
    }

    public IImageGenerator CreateImageGenerator(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => throw new NotSupportedException("Google image generation is not yet supported via Microsoft.Extensions.AI. Use OpenAI or AzureOpenAI.");

    public ValueTask<VKResult<VKDecisionResponse>> EvaluateDecisionsAsync(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient,
        VKDecisionRequest request,
        TimeProvider timeProvider,
        CancellationToken cancellationToken = default)
        => GoogleDecisionClient.EvaluateAsync(options, httpClient, request, timeProvider, cancellationToken);

    public ValueTask<VKResult<IReadOnlyList<VKAIProviderModelInfo>>> ListModelsAsync(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient,
        CancellationToken cancellationToken = default)
        => GoogleModelDiscoveryClient.ListModelsAsync(options, httpClient, cancellationToken);

    public int? TryExtractHttpStatusCode(Exception exception) => exception switch
    {
        GoogleEmbeddingHttpException embedEx when embedEx.StatusCode > 0 => embedEx.StatusCode,
        GoogleAudioHttpException audioEx when audioEx.StatusCode > 0 => audioEx.StatusCode,
        Mscc.GenerativeAI.Types.GeminiApiTimeoutException geminiTimeoutEx when geminiTimeoutEx.Response is not null => (int)geminiTimeoutEx.Response.StatusCode,
        Mscc.GenerativeAI.Types.GeminiApiException geminiEx when geminiEx.Response is not null => (int)geminiEx.Response.StatusCode,
        _ => null
    };

    public TimeSpan? TryExtractRetryAfter(Exception exception, TimeProvider timeProvider) => exception switch
    {
        GoogleEmbeddingHttpException embedEx => ExtractRetryAfter(embedEx.RetryAfterHeader, embedEx.RetryAfterMsHeader, timeProvider),
        GoogleAudioHttpException audioEx => ExtractRetryAfter(audioEx.RetryAfterHeader, audioEx.RetryAfterMsHeader, timeProvider),
        Mscc.GenerativeAI.Types.GeminiApiTimeoutException geminiTimeoutEx => ExtractRetryAfter(geminiTimeoutEx.Response?.Headers, timeProvider),
        Mscc.GenerativeAI.Types.GeminiApiException geminiEx => ExtractRetryAfter(geminiEx.Response?.Headers, timeProvider),
        _ => null
    };

    public VKError? TryMapException(Exception exception, TimeProvider timeProvider)
    {
        if (exception is GoogleEmbeddingHttpException embedEx)
        {
            return MapStatusCode(
                embedEx.StatusCode,
                embedEx.ResponseBody,
                ExtractRetryAfter(embedEx.RetryAfterHeader, embedEx.RetryAfterMsHeader, timeProvider));
        }

        if (exception is GoogleAudioHttpException audioEx)
        {
            return MapStatusCode(
                audioEx.StatusCode,
                audioEx.ResponseBody,
                ExtractRetryAfter(audioEx.RetryAfterHeader, audioEx.RetryAfterMsHeader, timeProvider));
        }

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
            return HasTimeoutOrCancelException(geminiEx)
                ? VKAIErrors.Timeout
                : VKAIErrors.ProviderError;
        }

        return MapStatusCode(
            (int)response.StatusCode,
            geminiEx.Message,
            ExtractRetryAfter(response.Headers, timeProvider));
    }

    public string? TranslateResponseSchema(string rawJsonSchema)
        => GoogleSchemaSanitizer.Sanitize(rawJsonSchema);

    private static GoogleAI CreateGoogleClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        var apiKey = options.ApiKey?.Reveal() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new UnauthorizedAccessException("Google Gemini API key is required.");
        }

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

        if (!string.IsNullOrWhiteSpace(options.Endpoint))
        {
            requestOptions.BaseUrl = BuildBaseUrlTemplate(options.Endpoint);
        }

        return new GoogleAI(
            apiKey: apiKey,
            httpClientFactory: new ResilientHttpClientFactory(httpClient),
            requestOptions: requestOptions);
    }

    internal static VKError MapStatusCode(int statusCode, string message, TimeSpan? retryAfter)
    {
        return statusCode switch
        {
            (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden => VKAIErrors.AuthenticationFailed,
            (int)HttpStatusCode.TooManyRequests => VKAIErrors.RateLimited(retryAfter),
            (int)HttpStatusCode.RequestTimeout => VKAIErrors.Timeout,
            (int)HttpStatusCode.NotFound => VKAIErrors.InvalidModel,
            (int)HttpStatusCode.BadRequest when IsContextWindowExceeded(message) => VKAIErrors.ContextWindowExceeded,
            (int)HttpStatusCode.BadRequest => VKAIErrors.InvalidRequest(message),
            (int)HttpStatusCode.GatewayTimeout => VKAIErrors.OutcomeUnknown,
            >= (int)HttpStatusCode.InternalServerError => VKAIErrors.ServiceUnavailable,
            _ => VKAIErrors.ProviderError
        };
    }

    private static bool IsContextWindowExceeded(string? message)
        => !string.IsNullOrWhiteSpace(message) &&
           (message.Contains("context_length_exceeded", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("exceeds the maximum number of tokens", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("maximum context length", StringComparison.OrdinalIgnoreCase) ||
            (message.Contains("token", StringComparison.OrdinalIgnoreCase) &&
             message.Contains("exceed", StringComparison.OrdinalIgnoreCase)));

    private static bool HasTimeoutOrCancelException(Exception exception)
    {
        for (Exception? current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is TimeoutException or OperationCanceledException)
            {
                return true;
            }

            if (current is AggregateException agg)
            {
                foreach (var inner in agg.InnerExceptions)
                {
                    if (inner is TimeoutException or OperationCanceledException || HasTimeoutOrCancelException(inner))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static string BuildBaseUrlTemplate(string endpoint)
    {
        var trimmed = endpoint.Trim().TrimEnd('/');
        if (trimmed.Contains("{model}", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        if (trimmed.EndsWith("/v1beta", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^"/v1beta".Length];
        }
        else if (trimmed.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^"/v1".Length];
        }

        return $"{trimmed.TrimEnd('/')}/{{version}}/{{model}}:{{method}}";
    }

    internal static TimeSpan? ExtractRetryAfter(
        RetryConditionHeaderValue? retryAfter,
        string? rawRetryAfterMs,
        TimeProvider timeProvider)
    {
        if (retryAfter is not null)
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

        if (!string.IsNullOrWhiteSpace(rawRetryAfterMs) &&
            double.TryParse(rawRetryAfterMs, NumberStyles.Float, CultureInfo.InvariantCulture, out double ms) &&
            double.IsFinite(ms) &&
            ms > 0)
        {
            return TimeSpan.FromMilliseconds(ms);
        }

        return null;
    }

    internal static TimeSpan? ExtractRetryAfter(HttpResponseHeaders? headers, TimeProvider timeProvider)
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

    private sealed class ResilientHttpClientFactory(HttpClient httpClient) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => httpClient;
    }
}
