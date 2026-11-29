#pragma warning disable MEAI001

using System;
using System.ClientModel;
using System.ClientModel.Primitives;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using Azure.AI.OpenAI;
using Microsoft.Extensions.AI;
using OpenAI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.OpenAI.Common.Shared;

/// <summary>
/// Shared OpenAI and Azure OpenAI wire client construction and <see cref="ClientResultException"/> diagnostics helpers.
/// </summary>
internal static class OpenAIClientFactoryHelper
{
    internal static IChatClient CreateChatClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var rawModelId = options.Provider == VKAIProviderType.AzureOpenAI
            ? (options.ChatModelId ?? throw new InvalidOperationException("ChatModelId (Deployment Name) is required for Azure OpenAI."))
            : (options.ChatModelId ?? "gpt-4o-mini");
        var modelId = options.ResolveModelOrDeployment(rawModelId) ?? rawModelId;

        var client = CreateOpenAICompatibleClient(options, httpClient, "chat");
        return client.GetChatClient(modelId).AsIChatClient();
    }

    internal static IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var rawModelId = options.Provider == VKAIProviderType.AzureOpenAI
            ? (options.EmbeddingModelId ?? throw new InvalidOperationException("EmbeddingModelId (Deployment Name) is required for Azure OpenAI."))
            : (options.EmbeddingModelId ?? "text-embedding-3-small");
        var modelId = options.ResolveModelOrDeployment(rawModelId) ?? rawModelId;

        var client = CreateOpenAICompatibleClient(options, httpClient, "embeddings");
        return client.GetEmbeddingClient(modelId).AsIEmbeddingGenerator();
    }

    internal static ITextToSpeechClient CreateTextToSpeechClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var rawModelId = options.SpeechModelId ?? options.ChatModelId ?? "tts-1";
        var modelId = options.ResolveModelOrDeployment(rawModelId) ?? rawModelId;
        var client = CreateOpenAICompatibleClient(options, httpClient, "text-to-speech");
        return client.GetAudioClient(modelId).AsITextToSpeechClient();
    }

    internal static ISpeechToTextClient CreateSpeechToTextClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var rawModelId = options.TranscriptionModelId ?? options.ChatModelId ?? "whisper-1";
        var modelId = options.ResolveModelOrDeployment(rawModelId) ?? rawModelId;
        var client = CreateOpenAICompatibleClient(options, httpClient, "speech-to-text");
        return client.GetAudioClient(modelId).AsISpeechToTextClient();
    }

    internal static IImageGenerator CreateImageGenerator(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var rawModelId = options.ImageModelId ?? options.ChatModelId ?? "dall-e-3";
        var modelId = options.ResolveModelOrDeployment(rawModelId) ?? rawModelId;
        var client = CreateOpenAICompatibleClient(options, httpClient, "image generation");
        return client.GetImageClient(modelId).AsIImageGenerator();
    }

    internal static int? TryExtractHttpStatusCode(Exception exception)
        => exception is ClientResultException clientEx && clientEx.Status > 0
            ? clientEx.Status
            : null;

    internal static TimeSpan? TryExtractRetryAfter(Exception exception, TimeProvider timeProvider)
    {
        if (exception is not ClientResultException clientEx)
        {
            return null;
        }

        return ExtractRetryAfter(clientEx.GetRawResponse()?.Headers, timeProvider);
    }

    internal static VKError? TryMapException(Exception exception, TimeProvider timeProvider)
    {
        if (exception is not ClientResultException clientEx)
        {
            return null;
        }

        return clientEx.Status switch
        {
            (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden => VKAIErrors.AuthenticationFailed,
            (int)HttpStatusCode.TooManyRequests => VKAIErrors.RateLimited(ExtractRetryAfter(clientEx.GetRawResponse()?.Headers, timeProvider)),
            (int)HttpStatusCode.RequestTimeout => VKAIErrors.Timeout,
            (int)HttpStatusCode.NotFound => VKAIErrors.InvalidModel,
            (int)HttpStatusCode.BadRequest when clientEx.Message.Contains("context_length_exceeded", StringComparison.OrdinalIgnoreCase) => VKAIErrors.ContextWindowExceeded,
            (int)HttpStatusCode.BadRequest => VKAIErrors.InvalidRequest(clientEx.Message),
            >= (int)HttpStatusCode.InternalServerError => VKAIErrors.ServiceUnavailable,
            _ => VKAIErrors.ProviderError
        };
    }

    private static OpenAIClient CreateOpenAICompatibleClient(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient,
        string operationContext)
    {
        var apiKey = options.ApiKey?.Reveal() ?? string.Empty;

        if (options.Provider == VKAIProviderType.AzureOpenAI)
        {
            var endpoint = options.Endpoint ?? throw new InvalidOperationException($"Endpoint is required for Azure OpenAI {operationContext}.");
            var azureOptions = new AzureOpenAIClientOptions
            {
                RetryPolicy = new ClientRetryPolicy(maxRetries: 0),
                Transport = new HttpClientPipelineTransport(httpClient)
            };

            if (options.TimeoutSeconds > 0)
            {
                azureOptions.NetworkTimeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
            }

            return new AzureOpenAIClient(new Uri(endpoint), new ApiKeyCredential(apiKey), azureOptions);
        }

        var openAIOptions = new OpenAIClientOptions
        {
            RetryPolicy = new ClientRetryPolicy(maxRetries: 0),
            Transport = new HttpClientPipelineTransport(httpClient)
        };

        if (options.Endpoint is not null)
        {
            openAIOptions.Endpoint = new Uri(options.Endpoint);
        }

        if (options.TimeoutSeconds > 0)
        {
            openAIOptions.NetworkTimeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        }

        if (!string.IsNullOrEmpty(options.OrganizationId))
        {
            openAIOptions.OrganizationId = options.OrganizationId;
        }

        if (!string.IsNullOrEmpty(options.ProjectId))
        {
            openAIOptions.ProjectId = options.ProjectId;
        }

        return new OpenAIClient(new ApiKeyCredential(apiKey), openAIOptions);
    }

    private static TimeSpan? ExtractRetryAfter(PipelineResponseHeaders? headers, TimeProvider timeProvider)
    {
        if (headers is null)
        {
            return null;
        }

        if (headers.TryGetValue("Retry-After", out string? rawRetryAfter))
        {
            TimeSpan? parsed = ParseRawValue(rawRetryAfter, timeProvider);
            if (parsed.HasValue)
            {
                return parsed;
            }
        }

        if (headers.TryGetValue("retry-after-ms", out string? rawMs))
        {
            TimeSpan? parsedMs = ParseMilliseconds(rawMs);
            if (parsedMs.HasValue)
            {
                return parsedMs;
            }
        }

        return null;
    }

    private static TimeSpan? ParseRawValue(string? rawValue, TimeProvider timeProvider)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return null;
        }

        if (RetryConditionHeaderValue.TryParse(rawValue, out RetryConditionHeaderValue? parsed))
        {
            if (parsed.Delta is { } delta && delta > TimeSpan.Zero)
            {
                return delta;
            }

            if (parsed.Date is { } date)
            {
                TimeSpan diff = date - timeProvider.GetUtcNow();
                return diff > TimeSpan.Zero ? diff : null;
            }
        }

        if (double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) &&
            double.IsFinite(seconds) &&
            seconds > 0)
        {
            return TimeSpan.FromSeconds(seconds);
        }

        return null;
    }

    private static TimeSpan? ParseMilliseconds(string? rawValue)
    {
        if (!string.IsNullOrWhiteSpace(rawValue) &&
            double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double ms) &&
            double.IsFinite(ms) &&
            ms > 0)
        {
            return TimeSpan.FromMilliseconds(ms);
        }

        return null;
    }
}
