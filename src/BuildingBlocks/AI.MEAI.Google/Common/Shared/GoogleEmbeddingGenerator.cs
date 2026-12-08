using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Google.Common.Shared;

internal sealed class GoogleEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    private const string DefaultBaseUri = "https://generativelanguage.googleapis.com";

    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly string _defaultModelId;
    private readonly string _baseUri;
    private readonly EmbeddingGeneratorMetadata _metadata;

    public GoogleEmbeddingGenerator(
        HttpClient httpClient,
        string apiKey,
        string defaultModelId,
        string? endpoint = null)
    {
        _httpClient = VKGuard.NotNull(httpClient);
        _apiKey = apiKey ?? string.Empty;
        _defaultModelId = NormalizeModelName(VKGuard.NotNullOrWhiteSpace(defaultModelId));
        _baseUri = NormalizeBaseUri(endpoint);
        _metadata = new EmbeddingGeneratorMetadata("Google", new Uri(_baseUri), _defaultModelId);
    }

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(values);

        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            throw new UnauthorizedAccessException("Google Gemini API key is required.");
        }

        var inputList = values as IReadOnlyList<string> ?? [.. values];
        if (inputList.Count == 0)
        {
            return new GeneratedEmbeddings<Embedding<float>>();
        }

        var effectiveModel = NormalizeModelName(
            !string.IsNullOrWhiteSpace(options?.ModelId) ? options.ModelId : _defaultModelId);
        int? dimensions = options?.Dimensions is > 0 ? options.Dimensions : null;

        string url;
        JsonObject payload;

        if (inputList.Count == 1)
        {
            url = $"{_baseUri}/v1beta/models/{Uri.EscapeDataString(effectiveModel)}:embedContent";
            payload = CreateEmbedRequestObject(effectiveModel, inputList[0], dimensions);
        }
        else
        {
            url = $"{_baseUri}/v1beta/models/{Uri.EscapeDataString(effectiveModel)}:batchEmbedContents";
            var requests = new JsonArray();
            foreach (var text in inputList)
            {
                requests.Add(CreateEmbedRequestObject(effectiveModel, text, dimensions));
            }

            payload = new JsonObject
            {
                ["requests"] = requests
            };
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.TryAddWithoutValidation("x-goog-api-key", _apiKey);
        request.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
            .ConfigureAwait(false);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            RetryConditionHeaderValue? retryAfter = response.Headers.RetryAfter;
            string? retryAfterMs = null;
            if (response.Headers.TryGetValues("retry-after-ms", out var msValues))
            {
                retryAfterMs = msValues.FirstOrDefault(static v => !string.IsNullOrWhiteSpace(v));
            }

            throw new GoogleEmbeddingHttpException(
                (int)response.StatusCode,
                retryAfter,
                retryAfterMs,
                responseBody);
        }

        using var doc = JsonDocument.Parse(responseBody);
        var embeddings = new GeneratedEmbeddings<Embedding<float>>();

        if (inputList.Count == 1)
        {
            var valuesElement = doc.RootElement.GetProperty("embedding").GetProperty("values");
            embeddings.Add(new Embedding<float>(ReadFloatVector(valuesElement))
            {
                ModelId = effectiveModel
            });
        }
        else
        {
            var itemsElement = doc.RootElement.GetProperty("embeddings");
            foreach (var item in itemsElement.EnumerateArray())
            {
                var valuesElement = item.GetProperty("values");
                embeddings.Add(new Embedding<float>(ReadFloatVector(valuesElement))
                {
                    ModelId = effectiveModel
                });
            }
        }

        return embeddings;
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        VKGuard.NotNull(serviceType);

        if (serviceKey is not null)
        {
            return null;
        }

        if (serviceType == typeof(EmbeddingGeneratorMetadata))
        {
            return _metadata;
        }

        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
        // Intentionally do not dispose the externally injected HttpClient.
    }

    private static JsonObject CreateEmbedRequestObject(string modelName, string text, int? dimensions)
    {
        var obj = new JsonObject
        {
            ["model"] = $"models/{modelName}",
            ["content"] = new JsonObject
            {
                ["parts"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["text"] = text ?? string.Empty
                    }
                }
            }
        };

        if (dimensions.HasValue)
        {
            obj["outputDimensionality"] = dimensions.Value;
        }

        return obj;
    }

    private static float[] ReadFloatVector(JsonElement valuesElement)
    {
        var length = valuesElement.GetArrayLength();
        var result = new float[length];
        var index = 0;
        foreach (var element in valuesElement.EnumerateArray())
        {
            result[index++] = element.GetSingle();
        }

        return result;
    }

    private static string NormalizeModelName(string modelId)
    {
        var trimmed = modelId.Trim();
        return trimmed.StartsWith("models/", StringComparison.OrdinalIgnoreCase)
            ? trimmed["models/".Length..]
            : trimmed;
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
}
