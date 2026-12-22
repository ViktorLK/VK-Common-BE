using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Ollama.Common.Shared;

/// <summary>
/// Queries the local or remote Ollama <c>GET /api/tags</c> endpoint to list pulled models.
/// </summary>
internal static class OllamaModelDiscoveryClient
{
    private const string DefaultEndpoint = "http://localhost:11434";

    internal static async ValueTask<VKResult<IReadOnlyList<VKAIProviderModelInfo>>> ListModelsAsync(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);

        var baseUri = string.IsNullOrWhiteSpace(options.Endpoint)
            ? DefaultEndpoint
            : options.Endpoint.Trim().TrimEnd('/');
        var requestUri = $"{baseUri}/api/tags";

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);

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
                VKError.Failure("AI.MEAI.Ollama.ModelDiscoveryFailed", $"Failed to reach Ollama at '{baseUri}': {ex.Message}"));
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                return VKResult.Failure<IReadOnlyList<VKAIProviderModelInfo>>(
                    VKError.Failure("AI.MEAI.Ollama.ModelDiscoveryHttpError", $"Ollama /api/tags returned HTTP {statusCode}."));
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

                    var id = nameEl.GetString();
                    if (string.IsNullOrWhiteSpace(id))
                    {
                        continue;
                    }

                    string? family = null;
                    if (item.TryGetProperty("details", out var detailsEl) &&
                        detailsEl.ValueKind == JsonValueKind.Object &&
                        detailsEl.TryGetProperty("family", out var familyEl) &&
                        familyEl.ValueKind == JsonValueKind.String)
                    {
                        family = familyEl.GetString();
                    }

                    IReadOnlyList<string> capabilities = id.Contains("embed", StringComparison.OrdinalIgnoreCase)
                        ? ["embedding"]
                        : ["chat"];

                    models.Add(new VKAIProviderModelInfo
                    {
                        Id = id,
                        DisplayName = id,
                        Provider = VKAIProviderType.Ollama,
                        Capabilities = capabilities,
                        OwnedBy = family ?? "ollama"
                    });
                }
            }

                models.Sort(static (a, b) => string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase));
                return VKResult.Success<IReadOnlyList<VKAIProviderModelInfo>>(models);
            }
        }
    }
}
