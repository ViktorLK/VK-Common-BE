#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using Microsoft.Extensions.AI;
using OllamaSharp;
using OllamaSharp.Models.Exceptions;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Ollama.Common.Shared;

internal sealed class OllamaProviderAdapter : IVKMEAIProviderAdapter
{
    public VKAIProviderType Provider => VKAIProviderType.Ollama;

    public IChatClient CreateChatClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var endpoint = options.Endpoint ?? "http://localhost:11434";
        var modelId = options.ChatModelId ?? "llama3.2";

        ConfigureBaseAddress(httpClient, endpoint);

        // OllamaSharp 5.5.2 has no internal retry mechanism; outbound retries are governed solely by AIMEAITransportResilienceHandler.
        return new OllamaApiClient(httpClient, modelId);
    }

    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var endpoint = options.Endpoint ?? "http://localhost:11434";
        var modelId = options.EmbeddingModelId ?? "nomic-embed-text";

        ConfigureBaseAddress(httpClient, endpoint);

        // OllamaSharp 5.5.2 has no internal retry mechanism; outbound retries are governed solely by AIMEAITransportResilienceHandler.
        return new OllamaApiClient(httpClient, modelId);
    }

    public ITextToSpeechClient CreateTextToSpeechClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => throw new NotSupportedException($"Provider '{Provider}' is not supported for text-to-speech.");

    public ISpeechToTextClient CreateSpeechToTextClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => throw new NotSupportedException($"Provider '{Provider}' is not supported for speech-to-text.");

    public IImageGenerator CreateImageGenerator(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => throw new NotSupportedException($"Provider '{Provider}' is not supported for image generation.");

    public ValueTask<VKResult<IReadOnlyList<VKAIProviderModelInfo>>> ListModelsAsync(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient,
        CancellationToken cancellationToken = default)
        => OllamaModelDiscoveryClient.ListModelsAsync(options, httpClient, cancellationToken);

    public int? TryExtractHttpStatusCode(Exception exception)
    {
        if (exception is not OllamaException ollamaEx)
        {
            return null;
        }

        return IsModelNotFoundMessage(ollamaEx.Message) ? 404 : 400;
    }

    public VKError? TryMapException(Exception exception, TimeProvider timeProvider)
    {
        _ = timeProvider;

        if (exception is OllamaException ollamaEx)
        {
            if (IsContextWindowExceededMessage(ollamaEx.Message))
            {
                return VKAIErrors.ContextWindowExceeded;
            }

            if (IsModelNotFoundMessage(ollamaEx.Message))
            {
                return VKAIErrors.InvalidModel;
            }

            return VKAIErrors.InvalidRequest(ollamaEx.Message);
        }

        if (exception is InvalidOperationException ioe &&
            ioe.Message.Contains("Done=true", StringComparison.OrdinalIgnoreCase))
        {
            return VKAIErrors.ProviderError;
        }

        return null;
    }

    private static void ConfigureBaseAddress(HttpClient httpClient, string endpoint)
    {
        var targetUri = new Uri(endpoint, UriKind.Absolute);
        if (httpClient.BaseAddress is null)
        {
            httpClient.BaseAddress = targetUri;
            return;
        }

        if (!UriEqualsIgnoreTrailingSlash(httpClient.BaseAddress, targetUri))
        {
            throw new InvalidOperationException(
                $"Injected HttpClient already has BaseAddress '{httpClient.BaseAddress}' which conflicts with configured Ollama Endpoint '{targetUri}'.");
        }
    }

    private static bool UriEqualsIgnoreTrailingSlash(Uri left, Uri right)
        => string.Equals(left.Scheme, right.Scheme, StringComparison.OrdinalIgnoreCase) &&
           string.Equals(left.Host, right.Host, StringComparison.OrdinalIgnoreCase) &&
           left.Port == right.Port &&
           string.Equals(left.AbsolutePath.TrimEnd('/'), right.AbsolutePath.TrimEnd('/'), StringComparison.Ordinal);

    private static bool IsModelNotFoundMessage(string? message)
        => !string.IsNullOrWhiteSpace(message) &&
           message.Contains("not found", StringComparison.OrdinalIgnoreCase) &&
           message.Contains("model", StringComparison.OrdinalIgnoreCase);

    private static bool IsContextWindowExceededMessage(string? message)
        => !string.IsNullOrWhiteSpace(message) &&
           (message.Contains("context_length_exceeded", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("context length", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("too many tokens", StringComparison.OrdinalIgnoreCase));
}
