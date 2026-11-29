#pragma warning disable MEAI001

using System;
using System.Net.Http;
using Microsoft.Extensions.AI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.OpenAI.Common.Shared;

internal sealed class AzureOpenAIProviderAdapter : IVKMEAIProviderAdapter
{
    public VKAIProviderType Provider => VKAIProviderType.AzureOpenAI;

    public IChatClient CreateChatClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => OpenAIClientFactoryHelper.CreateChatClient(options, httpClient);

    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => OpenAIClientFactoryHelper.CreateEmbeddingGenerator(options, httpClient);

    public ITextToSpeechClient CreateTextToSpeechClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => OpenAIClientFactoryHelper.CreateTextToSpeechClient(options, httpClient);

    public ISpeechToTextClient CreateSpeechToTextClient(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => OpenAIClientFactoryHelper.CreateSpeechToTextClient(options, httpClient);

    public IImageGenerator CreateImageGenerator(VKAIMEAIProviderSettings options, HttpClient httpClient)
        => OpenAIClientFactoryHelper.CreateImageGenerator(options, httpClient);

    public int? TryExtractHttpStatusCode(Exception exception)
        => OpenAIClientFactoryHelper.TryExtractHttpStatusCode(exception);

    public TimeSpan? TryExtractRetryAfter(Exception exception, TimeProvider timeProvider)
        => OpenAIClientFactoryHelper.TryExtractRetryAfter(exception, timeProvider);

    public VKError? TryMapException(Exception exception, TimeProvider timeProvider)
        => OpenAIClientFactoryHelper.TryMapException(exception, timeProvider);

    public string? TranslateResponseSchema(string rawJsonSchema)
        => OpenAISchemaSanitizer.Sanitize(rawJsonSchema);
}
