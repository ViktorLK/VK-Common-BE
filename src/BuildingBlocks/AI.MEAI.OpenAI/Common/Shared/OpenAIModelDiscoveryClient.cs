using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.OpenAI.Common.Shared;

/// <summary>
/// Queries OpenAI and OpenAI-compatible <c>GET /v1/models</c> endpoints to discover live models.
/// </summary>
internal static class OpenAIModelDiscoveryClient
{
    private const string DefaultOpenAIEndpoint = "https://api.openai.com/v1";

    internal static async ValueTask<VKResult<IReadOnlyList<VKAIProviderModelInfo>>> ListModelsAsync(
        VKAIProviderType provider,
        VKAIMEAIProviderSettings options,
        HttpClient httpClient,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var apiKey = options.ApiKey?.Reveal();
        if (provider == VKAIProviderType.OpenAI && string.IsNullOrWhiteSpace(apiKey))
        {
            return VKResult.Failure<IReadOnlyList<VKAIProviderModelInfo>>(
                VKError.Validation("AI.MEAI.OpenAI.MissingApiKey", "An API key is required to list OpenAI models."));
        }

        var requestUri = BuildModelsUri(options.Endpoint);
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return VKResult.Failure<IReadOnlyList<VKAIProviderModelInfo>>(
                VKError.Failure("AI.MEAI.OpenAI.ModelDiscoveryFailed", $"Failed to reach {provider} models endpoint: {ex.Message}"));
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                return VKResult.Failure<IReadOnlyList<VKAIProviderModelInfo>>(
                    VKError.Failure("AI.MEAI.OpenAI.ModelDiscoveryHttpError", $"{provider} models endpoint returned HTTP {statusCode}."));
            }

            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

            var models = new List<VKAIProviderModelInfo>();
            if (doc.RootElement.TryGetProperty("data", out var dataEl) && dataEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in dataEl.EnumerateArray())
                {
                    if (!item.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    var id = idEl.GetString();
                    if (string.IsNullOrWhiteSpace(id))
                    {
                        continue;
                    }

                    var ownedBy = item.TryGetProperty("owned_by", out var ownerEl) && ownerEl.ValueKind == JsonValueKind.String
                        ? ownerEl.GetString()
                        : null;

                    models.Add(new VKAIProviderModelInfo
                    {
                        Id = id,
                        DisplayName = id,
                        Provider = provider,
                        Capabilities = InferCapabilities(id),
                        OwnedBy = ownedBy
                    });
                }
            }

                models.Sort(static (a, b) => string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase));
                return VKResult.Success<IReadOnlyList<VKAIProviderModelInfo>>(models);
            }
        }
    }

    private static string BuildModelsUri(string? endpoint)
    {
        var raw = string.IsNullOrWhiteSpace(endpoint) ? DefaultOpenAIEndpoint : endpoint.Trim().TrimEnd('/');
        if (raw.EndsWith("/models", StringComparison.OrdinalIgnoreCase))
        {
            return raw;
        }

        if (Uri.TryCreate(raw, UriKind.Absolute, out var uri))
        {
            var path = uri.AbsolutePath.TrimEnd('/');
            if (string.IsNullOrEmpty(path))
            {
                return $"{raw}/v1/models";
            }
        }

        return $"{raw}/models";
    }

    private static IReadOnlyList<string> InferCapabilities(string modelId)
    {
        if (modelId.Contains("whisper", StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains("transcribe", StringComparison.OrdinalIgnoreCase))
        {
            return ["stt"];
        }

        if (modelId.Contains("tts", StringComparison.OrdinalIgnoreCase))
        {
            return ["tts"];
        }

        if (modelId.Contains("embedding", StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains("embed", StringComparison.OrdinalIgnoreCase))
        {
            return ["embedding"];
        }

        if (modelId.Contains("dall-e", StringComparison.OrdinalIgnoreCase) ||
            modelId.Contains("gpt-image", StringComparison.OrdinalIgnoreCase))
        {
            return ["image"];
        }

        return ["chat"];
    }
}
