#pragma warning disable MEAI001

using System;
using System.ClientModel;
using System.ClientModel.Primitives;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of inner MEAI clients is transferred to the returned delegating wrapper.")]
    internal static IChatClient CreateChatClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var rawModelId = options.Provider == VKAIProviderType.AzureOpenAI
            ? (options.ChatModelId ?? throw new InvalidOperationException("ChatModelId (Deployment Name) is required for Azure OpenAI."))
            : (options.ChatModelId ?? "gpt-4o-mini");
        var modelId = options.ResolveModelOrDeployment(rawModelId) ?? rawModelId;

        var client = CreateOpenAICompatibleClient(options, httpClient, "chat");
        var baseClient = client.GetChatClient(modelId).AsIChatClient();

        if (options.Provider == VKAIProviderType.AzureOpenAI)
        {
            var routedClient = new AzureDeploymentRoutingChatClient(client, options, modelId, baseClient);
            return new OpenAIStrictStructuredOutputChatClient(routedClient);
        }

        return options.Provider == VKAIProviderType.OpenAI
            ? new OpenAIStrictStructuredOutputChatClient(baseClient)
            : new OpenAICompatibleStructuredOutputChatClient(baseClient);
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of inner embedding generator is transferred to AzureDeploymentRoutingEmbeddingGenerator.")]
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
        var baseGenerator = client.GetEmbeddingClient(modelId).AsIEmbeddingGenerator();

        return options.Provider == VKAIProviderType.AzureOpenAI
            ? new AzureDeploymentRoutingEmbeddingGenerator(client, options, modelId, baseGenerator)
            : baseGenerator;
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of inner TTS client is transferred to OpenAIModelRoutingTextToSpeechClient.")]
    internal static ITextToSpeechClient CreateTextToSpeechClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var rawModelId = options.SpeechModelId ?? options.ChatModelId ?? "tts-1";
        var modelId = options.ResolveModelOrDeployment(rawModelId) ?? rawModelId;
        var client = CreateOpenAICompatibleClient(options, httpClient, "text-to-speech");
        var baseClient = client.GetAudioClient(modelId).AsITextToSpeechClient();
        return new OpenAIModelRoutingTextToSpeechClient(client, options, modelId, baseClient);
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of inner STT client is transferred to OpenAIModelRoutingSpeechToTextClient.")]
    internal static ISpeechToTextClient CreateSpeechToTextClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var rawModelId = options.TranscriptionModelId ?? options.ChatModelId ?? "whisper-1";
        var modelId = options.ResolveModelOrDeployment(rawModelId) ?? rawModelId;
        var client = CreateOpenAICompatibleClient(options, httpClient, "speech-to-text");
        var baseClient = client.GetAudioClient(modelId).AsISpeechToTextClient();
        return new OpenAIModelRoutingSpeechToTextClient(client, options, modelId, baseClient);
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of inner image generator is transferred to OpenAIModelRoutingImageGenerator.")]
    internal static IImageGenerator CreateImageGenerator(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var rawModelId = options.ImageModelId ?? options.ChatModelId ?? "dall-e-3";
        var modelId = options.ResolveModelOrDeployment(rawModelId) ?? rawModelId;
        var client = CreateOpenAICompatibleClient(options, httpClient, "image generation");
        var baseGenerator = client.GetImageClient(modelId).AsIImageGenerator();
        return new OpenAIModelRoutingImageGenerator(client, options, modelId, baseGenerator);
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
            (int)HttpStatusCode.BadRequest when IsContextWindowExceeded(clientEx.Message) => VKAIErrors.ContextWindowExceeded,
            (int)HttpStatusCode.BadRequest => VKAIErrors.InvalidRequest(clientEx.Message),
            (int)HttpStatusCode.GatewayTimeout => VKAIErrors.OutcomeUnknown,
            >= (int)HttpStatusCode.InternalServerError => VKAIErrors.ServiceUnavailable,
            _ => VKAIErrors.ProviderError
        };
    }

    private static bool IsContextWindowExceeded(string? message)
        => !string.IsNullOrWhiteSpace(message) &&
           (message.Contains("context_length_exceeded", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("maximum context length", StringComparison.OrdinalIgnoreCase));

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

            return new AzureOpenAIClient(new Uri(endpoint), new ApiKeyCredential(apiKey), azureOptions);
        }

        var openAIOptions = new OpenAIClientOptions
        {
            RetryPolicy = new ClientRetryPolicy(maxRetries: 0),
            Transport = new HttpClientPipelineTransport(httpClient)
        };

        if (!string.IsNullOrWhiteSpace(options.Endpoint))
        {
            openAIOptions.Endpoint = new Uri(options.Endpoint);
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

    private sealed class OpenAIStrictStructuredOutputChatClient(IChatClient innerClient) : DelegatingChatClient(innerClient)
    {
        public override Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
            => base.GetResponseAsync(messages, PrepareOpenAIOptions(options), cancellationToken);

        public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
            => base.GetStreamingResponseAsync(messages, PrepareOpenAIOptions(options), cancellationToken);

        private static ChatOptions? PrepareOpenAIOptions(ChatOptions? options)
        {
            if (options?.ResponseFormat is not ChatResponseFormatJson { Schema: { } schemaElement } jsonFormat)
            {
                return options;
            }

            var sanitizedJson = OpenAISchemaSanitizer.Sanitize(schemaElement.GetRawText());
            var schemaName = NormalizeSchemaName(jsonFormat.SchemaName);
            var schemaDescription = jsonFormat.SchemaDescription;

            var cloned = options.Clone();
            var existingFactory = cloned.RawRepresentationFactory;

            // Prevent Microsoft.Extensions.AI.OpenAI from overwriting ChatCompletionOptions.ResponseFormat with a non-strict format.
            cloned.ResponseFormat = null;
            cloned.RawRepresentationFactory = client =>
            {
                var completionOptions = existingFactory?.Invoke(client) as global::OpenAI.Chat.ChatCompletionOptions
                    ?? new global::OpenAI.Chat.ChatCompletionOptions();
                completionOptions.ResponseFormat = global::OpenAI.Chat.ChatResponseFormat.CreateJsonSchemaFormat(
                    jsonSchemaFormatName: schemaName,
                    jsonSchema: BinaryData.FromString(sanitizedJson),
                    jsonSchemaFormatDescription: schemaDescription,
                    jsonSchemaIsStrict: true);
                return completionOptions;
            };

            return cloned;
        }

        private static string NormalizeSchemaName(string? rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName))
            {
                return "structured_output";
            }

            var sb = new StringBuilder(Math.Min(rawName.Length, 64));
            foreach (char c in rawName)
            {
                if (sb.Length >= 64)
                {
                    break;
                }

                sb.Append(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_');
            }

            return sb.Length > 0 ? sb.ToString() : "structured_output";
        }
    }
}
