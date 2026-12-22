#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI;

/// <summary>
/// Public seam abstraction for creating vendor-specific MEAI clients and extracting vendor exception metadata
/// without coupling core AI.MEAI to concrete vendor SDKs (ARCH-02, MEA-02).
/// </summary>
// [ARCH-02] [AP.03] [MEA-02]
public interface IVKMEAIProviderAdapter
{
    /// <summary>
    /// Gets the AI provider platform handled by this adapter.
    /// </summary>
    VKAIProviderType Provider { get; }

    /// <summary>
    /// Creates an <see cref="IChatClient"/> configured with the supplied provider settings and resilient <see cref="HttpClient"/>.
    /// </summary>
    IChatClient CreateChatClient(VKAIMEAIProviderSettings options, HttpClient httpClient);

    /// <summary>
    /// Creates an <see cref="IEmbeddingGenerator{TInput, TEmbedding}"/> configured with the supplied provider settings and resilient <see cref="HttpClient"/>.
    /// </summary>
    IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(VKAIMEAIProviderSettings options, HttpClient httpClient);

    /// <summary>
    /// Creates an <see cref="ITextToSpeechClient"/> configured with the supplied provider settings and resilient <see cref="HttpClient"/>.
    /// </summary>
    ITextToSpeechClient CreateTextToSpeechClient(VKAIMEAIProviderSettings options, HttpClient httpClient);

    /// <summary>
    /// Creates an <see cref="ISpeechToTextClient"/> configured with the supplied provider settings and resilient <see cref="HttpClient"/>.
    /// </summary>
    ISpeechToTextClient CreateSpeechToTextClient(VKAIMEAIProviderSettings options, HttpClient httpClient);

    /// <summary>
    /// Creates an <see cref="IImageGenerator"/> configured with the supplied provider settings and resilient <see cref="HttpClient"/>.
    /// </summary>
    IImageGenerator CreateImageGenerator(VKAIMEAIProviderSettings options, HttpClient httpClient);

    /// <summary>
    /// Attempts to extract an HTTP status code from a vendor SDK exception.
    /// </summary>
    int? TryExtractHttpStatusCode(Exception exception) => null;

    /// <summary>
    /// Attempts to extract a positive retry-after delay from a vendor SDK exception.
    /// </summary>
    TimeSpan? TryExtractRetryAfter(Exception exception, TimeProvider timeProvider) => null;

    /// <summary>
    /// Attempts to map a vendor SDK exception to a typed <see cref="VKError"/>.
    /// </summary>
    VKError? TryMapException(Exception exception, TimeProvider timeProvider) => null;

    /// <summary>
    /// Translates a provider-neutral JSON Schema into vendor-specific strict requirements, if required.
    /// Returns <see langword="null"/> when no vendor-specific rewrite is needed (<c>OWN-PROVIDER-TRANSLATION</c>).
    /// </summary>
    string? TranslateResponseSchema(string rawJsonSchema) => null;

    /// <summary>
    /// Evaluates a native Decisions batch request against this provider's HTTP endpoint.
    /// Returns <see cref="VKAIErrors.DecisionsNotSupported"/> by default for providers without native Decisions support.
    /// </summary>
    ValueTask<VKResult<VKDecisionResponse>> EvaluateDecisionsAsync(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient,
        VKDecisionRequest request,
        TimeProvider timeProvider,
        CancellationToken cancellationToken = default)
        => ValueTask.FromResult(VKResult.Failure<VKDecisionResponse>(VKAIErrors.DecisionsNotSupported));

    /// <summary>
    /// Lists models currently available from this provider endpoint using the supplied credentials and <see cref="HttpClient"/>.
    /// </summary>
    ValueTask<VKResult<IReadOnlyList<VKAIProviderModelInfo>>> ListModelsAsync(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient,
        CancellationToken cancellationToken = default)
        => ValueTask.FromResult(VKResult.Failure<IReadOnlyList<VKAIProviderModelInfo>>(
            VKError.Failure("AI.MEAI.ModelDiscoveryNotSupported", $"Provider '{Provider}' does not support dynamic model listing.")));
}
