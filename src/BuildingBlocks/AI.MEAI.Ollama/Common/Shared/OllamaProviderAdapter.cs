#pragma warning disable MEAI001

using System;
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

        // OllamaSharp 5.5.2 has no internal retry mechanism; outbound retries are governed solely by AIMEAITransportResilienceHandler.
        var client = new OllamaApiClient(httpClient, endpoint);
        client.SelectedModel = modelId;
        return client;
    }

    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var endpoint = options.Endpoint ?? "http://localhost:11434";
        var modelId = options.EmbeddingModelId ?? "nomic-embed-text";

        // OllamaSharp 5.5.2 has no internal retry mechanism; outbound retries are governed solely by AIMEAITransportResilienceHandler.
        var client = new OllamaApiClient(httpClient, endpoint);
        client.SelectedModel = modelId;
        return client;
    }

    public ITextToSpeechClient CreateTextToSpeechClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => throw new NotSupportedException($"Provider '{Provider}' is not supported for text-to-speech.");

    public ISpeechToTextClient CreateSpeechToTextClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => throw new NotSupportedException($"Provider '{Provider}' is not supported for speech-to-text.");

    public IImageGenerator CreateImageGenerator(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => throw new NotSupportedException($"Provider '{Provider}' is not supported for image generation.");

    public VKError? TryMapException(Exception exception, TimeProvider timeProvider)
    {
        _ = timeProvider;
        return exception is OllamaException ollamaEx
            ? VKAIErrors.InvalidRequest(ollamaEx.Message)
            : null;
    }
}
