using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Google.Common.Shared;

/// <summary>
/// Queries the Google Generative Language API (<c>GET /v1beta/models</c>) to discover live models.
/// </summary>
internal static class GoogleModelDiscoveryClient
{
    private const string DefaultBaseUri = "https://generativelanguage.googleapis.com";

    internal static async ValueTask<VKResult<IReadOnlyList<VKAIProviderModelInfo>>> ListModelsAsync(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var apiKey = options.ApiKey?.Reveal();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return VKResult.Failure<IReadOnlyList<VKAIProviderModelInfo>>(
                VKError.Validation("AI.MEAI.Google.MissingApiKey", "An API key is required to list Google models."));
        }

        var baseUri = NormalizeBaseUri(options.Endpoint);
        var requestUri = $"{baseUri}/v1beta/models?pageSize=200";

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);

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
                VKError.Failure("AI.MEAI.Google.ModelDiscoveryFailed", $"Failed to reach Google models endpoint: {ex.Message}"));
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                return VKResult.Failure<IReadOnlyList<VKAIProviderModelInfo>>(
                    VKError.Failure("AI.MEAI.Google.ModelDiscoveryHttpError", $"Google models endpoint returned HTTP {statusCode}."));
            }

            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

            var models = new List<VKAIProviderModelInfo>();
            if (doc.RootElement.TryGetProperty("models", out var modelsEl) && modelsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in modelsEl.EnumerateArray())
                {
                    if (!item.TryGetProperty("name", out var nameEl) || nameEl.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    var rawName = nameEl.GetString();
                    if (string.IsNullOrWhiteSpace(rawName))
                    {
                        continue;
                    }

                    var id = rawName.StartsWith("models/", StringComparison.OrdinalIgnoreCase)
                        ? rawName["models/".Length..]
                        : rawName;

                    var displayName = item.TryGetProperty("displayName", out var dnEl) && dnEl.ValueKind == JsonValueKind.String
                        ? dnEl.GetString()
                        : null;

                    int? inputLimit = item.TryGetProperty("inputTokenLimit", out var inEl) && inEl.TryGetInt32(out var inVal)
                        ? inVal
                        : null;

                    int? outputLimit = item.TryGetProperty("outputTokenLimit", out var outEl) && outEl.TryGetInt32(out var outVal)
                        ? outVal
                        : null;

                    var capabilities = ExtractCapabilities(id, item);

                    models.Add(new VKAIProviderModelInfo
                    {
                        Id = id,
                        DisplayName = displayName,
                        Provider = VKAIProviderType.Google,
                        Capabilities = capabilities,
                        InputTokenLimit = inputLimit,
                        OutputTokenLimit = outputLimit,
                        OwnedBy = "google"
                    });
                }
            }

                models.Sort(static (a, b) => string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase));
                return VKResult.Success<IReadOnlyList<VKAIProviderModelInfo>>(models);
            }
        }
    }

    private static string NormalizeBaseUri(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return DefaultBaseUri;
        }

        var trimmed = endpoint.Trim().TrimEnd('/');
        if (trimmed.EndsWith("/v1beta", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^"/v1beta".Length];
        }
        else if (trimmed.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^"/v1".Length];
        }

        return trimmed.TrimEnd('/');
    }

    private static List<string> ExtractCapabilities(string modelId, JsonElement item)
    {
        var caps = new List<string>(4);
        var hasGenerateContent = false;
        var hasEmbed = false;
        var hasPredict = false;

        if (item.TryGetProperty("supportedGenerationMethods", out var methodsEl) && methodsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var method in methodsEl.EnumerateArray())
            {
                if (method.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                var m = method.GetString();
                if (string.Equals(m, "generateContent", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(m, "bidiGenerateContent", StringComparison.OrdinalIgnoreCase))
                {
                    hasGenerateContent = true;
                }
                else if (string.Equals(m, "embedContent", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(m, "batchEmbedContents", StringComparison.OrdinalIgnoreCase))
                {
                    hasEmbed = true;
                }
                else if (string.Equals(m, "predict", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(m, "predictLongRunning", StringComparison.OrdinalIgnoreCase))
                {
                    hasPredict = true;
                }
            }
        }

        if (hasEmbed || modelId.Contains("embedding", StringComparison.OrdinalIgnoreCase))
        {
            caps.Add("embedding");
        }

        if (modelId.Contains("tts", StringComparison.OrdinalIgnoreCase))
        {
            caps.Add("tts");
        }
        else if (hasGenerateContent)
        {
            caps.Add("chat");
            if (modelId.Contains("gemini", StringComparison.OrdinalIgnoreCase))
            {
                caps.Add("stt");
            }
        }

        if (hasPredict || modelId.Contains("imagen", StringComparison.OrdinalIgnoreCase))
        {
            caps.Add("image");
        }

        return caps;
    }
}
