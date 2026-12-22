#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Google.Common.Shared;

/// <summary>
/// Gemini REST API implementation of <see cref="ITextToSpeechClient"/> using <c>responseModalities: ["AUDIO"]</c>
/// and automatic PCM-to-WAV encapsulation.
/// </summary>
internal sealed class GoogleTextToSpeechClient : ITextToSpeechClient
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly string _defaultModelId;
    private readonly string _baseUri;
    private readonly TextToSpeechClientMetadata _metadata;

    public GoogleTextToSpeechClient(
        HttpClient httpClient,
        string apiKey,
        string defaultModelId,
        string? endpoint = null)
    {
        _httpClient = VKGuard.NotNull(httpClient);
        _apiKey = apiKey ?? string.Empty;
        _defaultModelId = GoogleAudioHelpers.NormalizeModelName(VKGuard.NotNullOrWhiteSpace(defaultModelId));
        _baseUri = GoogleAudioHelpers.NormalizeBaseUri(endpoint);
        _metadata = new TextToSpeechClientMetadata("Google", new Uri(_baseUri), _defaultModelId);
    }

    public async Task<TextToSpeechResponse> GetAudioAsync(
        string text,
        TextToSpeechOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(text);

        EnsureApiKey();

        var effectiveModel = ResolveModel(options);
        var payload = BuildRequestPayload(text, options);
        var url = $"{_baseUri}/v1beta/models/{Uri.EscapeDataString(effectiveModel)}:generateContent";

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.TryAddWithoutValidation("x-goog-api-key", _apiKey);
        request.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
            .ConfigureAwait(false);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new GoogleAudioHttpException(
                "text-to-speech",
                (int)response.StatusCode,
                response.Headers.RetryAfter,
                GoogleAudioHelpers.ReadRetryAfterMs(response.Headers),
                responseBody);
        }

        var wantRawPcm = IsRawPcmFormatRequested(options);
        var contents = ExtractAudioContents(responseBody, wantRawPcm, out var responseId);

        return new TextToSpeechResponse(contents)
        {
            ModelId = effectiveModel,
            ResponseId = responseId
        };
    }

    public async IAsyncEnumerable<TextToSpeechResponseUpdate> GetStreamingAudioAsync(
        string text,
        TextToSpeechOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(text);

        EnsureApiKey();

        var effectiveModel = ResolveModel(options);
        var payload = BuildRequestPayload(text, options);
        var url = $"{_baseUri}/v1beta/models/{Uri.EscapeDataString(effectiveModel)}:streamGenerateContent?alt=sse";

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.TryAddWithoutValidation("x-goog-api-key", _apiKey);
        request.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new GoogleAudioHttpException(
                "text-to-speech",
                (int)response.StatusCode,
                response.Headers.RetryAfter,
                GoogleAudioHelpers.ReadRetryAfterMs(response.Headers),
                errorBody);
        }

        var wantRawPcm = IsRawPcmFormatRequested(options);
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var _ = stream.ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                break;
            }

            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var data = line["data:".Length..].Trim();
            if (string.IsNullOrEmpty(data) || string.Equals(data, "[DONE]", StringComparison.Ordinal))
            {
                continue;
            }

            var contents = ExtractAudioContents(data, wantRawPcm, out var responseId);
            if (contents.Count > 0)
            {
                yield return new TextToSpeechResponseUpdate(contents)
                {
                    ModelId = effectiveModel,
                    ResponseId = responseId
                };
            }
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        VKGuard.NotNull(serviceType);

        if (serviceKey is not null)
        {
            return null;
        }

        if (serviceType == typeof(TextToSpeechClientMetadata))
        {
            return _metadata;
        }

        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
        // Intentionally do not dispose the externally injected HttpClient.
    }

    private void EnsureApiKey()
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            throw new UnauthorizedAccessException("Google Gemini API key is required.");
        }
    }

    private string ResolveModel(TextToSpeechOptions? options)
        => GoogleAudioHelpers.NormalizeModelName(
            !string.IsNullOrWhiteSpace(options?.ModelId) ? options.ModelId : _defaultModelId);

    private static bool IsRawPcmFormatRequested(TextToSpeechOptions? options)
    {
        if (options?.AdditionalProperties is not null &&
            options.AdditionalProperties.TryGetValue("format", out var rawFmt) &&
            rawFmt is string fmt)
        {
            return string.Equals(fmt, "pcm", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(fmt, "raw", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    private static JsonObject BuildRequestPayload(string text, TextToSpeechOptions? options)
    {
        var voiceName = !string.IsNullOrWhiteSpace(options?.VoiceId)
            ? options.VoiceId.Trim()
            : GoogleAudioHelpers.DefaultTtsVoiceName;

        var promptText = text;
        if (options?.AdditionalProperties is not null &&
            options.AdditionalProperties.TryGetValue("style", out var rawStyle) &&
            rawStyle is string style &&
            !string.IsNullOrWhiteSpace(style))
        {
            promptText = $"Say in a {style.Trim()} tone: {text}";
        }

        return new JsonObject
        {
            ["contents"] = new JsonArray
            {
                new JsonObject
                {
                    ["parts"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["text"] = promptText
                        }
                    }
                }
            },
            ["generationConfig"] = new JsonObject
            {
                ["responseModalities"] = new JsonArray { "AUDIO" },
                ["speechConfig"] = new JsonObject
                {
                    ["voiceConfig"] = new JsonObject
                    {
                        ["prebuiltVoiceConfig"] = new JsonObject
                        {
                            ["voiceName"] = voiceName
                        }
                    }
                }
            }
        };
    }

    private static List<AIContent> ExtractAudioContents(string json, bool wantRawPcm, out string? responseId)
    {
        var contents = new List<AIContent>();
        responseId = null;

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("responseId", out var respIdProp) && respIdProp.ValueKind == JsonValueKind.String)
        {
            responseId = respIdProp.GetString();
        }

        if (!doc.RootElement.TryGetProperty("candidates", out var candidates) ||
            candidates.ValueKind != JsonValueKind.Array ||
            candidates.GetArrayLength() == 0)
        {
            return contents;
        }

        var candidate = candidates[0];
        if (!candidate.TryGetProperty("content", out var content) ||
            !content.TryGetProperty("parts", out var parts) ||
            parts.ValueKind != JsonValueKind.Array)
        {
            return contents;
        }

        foreach (var part in parts.EnumerateArray())
        {
            if (!part.TryGetProperty("inlineData", out var inlineData) ||
                inlineData.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (!inlineData.TryGetProperty("data", out var dataProp) || dataProp.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var base64 = dataProp.GetString();
            if (string.IsNullOrEmpty(base64))
            {
                continue;
            }

            var rawBytes = Convert.FromBase64String(base64);
            var mimeType = inlineData.TryGetProperty("mimeType", out var mimeProp) && mimeProp.ValueKind == JsonValueKind.String
                ? mimeProp.GetString()
                : null;

            if (!wantRawPcm && GoogleAudioHelpers.IsRawPcmMimeType(mimeType))
            {
                var sampleRate = GoogleAudioHelpers.ParsePcmSampleRate(mimeType);
                var wavBytes = GoogleAudioHelpers.WrapPcmAsWav(rawBytes, sampleRate);
                contents.Add(new DataContent(wavBytes, "audio/wav"));
            }
            else
            {
                var effectiveMime = !string.IsNullOrWhiteSpace(mimeType) ? mimeType : "audio/pcm";
                contents.Add(new DataContent(rawBytes, effectiveMime));
            }
        }

        return contents;
    }
}
