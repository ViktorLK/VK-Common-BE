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
/// Gemini REST API implementation of <see cref="ISpeechToTextClient"/> using multimodal <c>generateContent</c> with <c>inlineData</c>.
/// </summary>
internal sealed class GoogleSpeechToTextClient : ISpeechToTextClient
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly string _defaultModelId;
    private readonly string _baseUri;
    private readonly SpeechToTextClientMetadata _metadata;

    public GoogleSpeechToTextClient(
        HttpClient httpClient,
        string apiKey,
        string defaultModelId,
        string? endpoint = null)
    {
        _httpClient = VKGuard.NotNull(httpClient);
        _apiKey = apiKey ?? string.Empty;
        _defaultModelId = GoogleAudioHelpers.NormalizeModelName(VKGuard.NotNullOrWhiteSpace(defaultModelId));
        _baseUri = GoogleAudioHelpers.NormalizeBaseUri(endpoint);
        _metadata = new SpeechToTextClientMetadata("Google", new Uri(_baseUri), _defaultModelId);
    }

    public async Task<SpeechToTextResponse> GetTextAsync(
        Stream audioSpeechStream,
        SpeechToTextOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(audioSpeechStream);

        EnsureApiKey();

        var audioBytes = await GoogleAudioHelpers.ReadAllBytesAsync(audioSpeechStream, cancellationToken).ConfigureAwait(false);
        var effectiveModel = ResolveModel(options);
        var detailed = IsDetailedRequested(options);
        var payload = BuildRequestPayload(audioBytes, options, detailed);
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
                "speech-to-text",
                (int)response.StatusCode,
                response.Headers.RetryAfter,
                GoogleAudioHelpers.ReadRetryAfterMs(response.Headers),
                responseBody);
        }

        var rawText = ExtractCandidateText(responseBody);
        if (!detailed)
        {
            return new SpeechToTextResponse(rawText.Trim())
            {
                ModelId = effectiveModel
            };
        }

        return ParseDetailedResponse(rawText, effectiveModel, options?.SpeechLanguage);
    }

    public async IAsyncEnumerable<SpeechToTextResponseUpdate> GetStreamingTextAsync(
        Stream audioSpeechStream,
        SpeechToTextOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(audioSpeechStream);

        EnsureApiKey();

        var audioBytes = await GoogleAudioHelpers.ReadAllBytesAsync(audioSpeechStream, cancellationToken).ConfigureAwait(false);
        var effectiveModel = ResolveModel(options);
        var payload = BuildRequestPayload(audioBytes, options, detailed: false);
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
                "speech-to-text",
                (int)response.StatusCode,
                response.Headers.RetryAfter,
                GoogleAudioHelpers.ReadRetryAfterMs(response.Headers),
                errorBody);
        }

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

            var delta = ExtractCandidateText(data);
            if (!string.IsNullOrEmpty(delta))
            {
                yield return new SpeechToTextResponseUpdate(delta)
                {
                    ModelId = effectiveModel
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

        if (serviceType == typeof(SpeechToTextClientMetadata))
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

    private string ResolveModel(SpeechToTextOptions? options)
        => GoogleAudioHelpers.NormalizeModelName(
            !string.IsNullOrWhiteSpace(options?.ModelId) ? options.ModelId : _defaultModelId);

    private static bool IsDetailedRequested(SpeechToTextOptions? options)
    {
        if (options?.AdditionalProperties is null)
        {
            return false;
        }

        if (TryGetBool(options.AdditionalProperties, "enable_timestamps") ||
            TryGetBool(options.AdditionalProperties, "enable_diarization"))
        {
            return true;
        }

        return options.AdditionalProperties.TryGetValue("response_format", out var format) &&
               format is string fmt &&
               string.Equals(fmt, "verbose_json", StringComparison.OrdinalIgnoreCase);
    }

    private static JsonObject BuildRequestPayload(byte[] audioBytes, SpeechToTextOptions? options, bool detailed)
    {
        string? explicitMime = null;
        if (options?.AdditionalProperties is not null &&
            options.AdditionalProperties.TryGetValue("content_type", out var rawCt) &&
            rawCt is string ct &&
            !string.IsNullOrWhiteSpace(ct))
        {
            explicitMime = ct;
        }

        var mimeType = GoogleAudioHelpers.DetectAudioMimeType(audioBytes, explicitMime);
        var instruction = BuildInstruction(options, detailed);

        var generationConfig = new JsonObject();
        if (options?.AdditionalProperties is not null &&
            options.AdditionalProperties.TryGetValue("temperature", out var rawTemp))
        {
            if (rawTemp is float f)
            {
                generationConfig["temperature"] = f;
            }
            else if (rawTemp is double d)
            {
                generationConfig["temperature"] = d;
            }
        }

        if (detailed)
        {
            generationConfig["responseMimeType"] = "application/json";
        }

        var payload = new JsonObject
        {
            ["contents"] = new JsonArray
            {
                new JsonObject
                {
                    ["parts"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["text"] = instruction
                        },
                        new JsonObject
                        {
                            ["inlineData"] = new JsonObject
                            {
                                ["mimeType"] = mimeType,
                                ["data"] = Convert.ToBase64String(audioBytes)
                            }
                        }
                    }
                }
            }
        };

        if (generationConfig.Count > 0)
        {
            payload["generationConfig"] = generationConfig;
        }

        return payload;
    }

    private static string BuildInstruction(SpeechToTextOptions? options, bool detailed)
    {
        var translate = options?.AdditionalProperties is not null && TryGetBool(options.AdditionalProperties, "translate");
        var diarization = options?.AdditionalProperties is not null && TryGetBool(options.AdditionalProperties, "enable_diarization");
        var language = options?.SpeechLanguage;

        var sb = new StringBuilder();
        sb.Append(translate
            ? "Transcribe the following audio and translate it accurately into English."
            : "Transcribe the following audio accurately and verbatim.");

        if (!string.IsNullOrWhiteSpace(language))
        {
            sb.Append($" Expected spoken language: {language}.");
        }

        if (diarization)
        {
            sb.Append(" Distinguish different speakers when multiple speakers are present.");
        }

        if (detailed)
        {
            sb.Append(" Return strictly valid JSON with schema: {\"text\": string, \"language\": string, \"durationSeconds\": number, \"segments\": [{\"startSeconds\": number, \"endSeconds\": number, \"text\": string}]}. Do not include markdown fences or extra commentary.");
        }
        else
        {
            sb.Append(" Output ONLY the transcribed text with no extra commentary or markdown formatting.");
        }

        return sb.ToString();
    }

    private static string ExtractCandidateText(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("candidates", out var candidates) ||
            candidates.ValueKind != JsonValueKind.Array ||
            candidates.GetArrayLength() == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        var candidate = candidates[0];
        if (candidate.TryGetProperty("content", out var content) &&
            content.TryGetProperty("parts", out var parts) &&
            parts.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var textProp) && textProp.ValueKind == JsonValueKind.String)
                {
                    sb.Append(textProp.GetString());
                }
            }
        }

        return sb.ToString();
    }

    private static SpeechToTextResponse ParseDetailedResponse(string rawText, string modelId, string? fallbackLanguage)
    {
        var trimmed = rawText.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewline = trimmed.IndexOf('\n');
            var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (firstNewline >= 0 && lastFence > firstNewline)
            {
                trimmed = trimmed[(firstNewline + 1)..lastFence].Trim();
            }
        }

        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            var root = doc.RootElement;
            var text = root.TryGetProperty("text", out var textProp) && textProp.ValueKind == JsonValueKind.String
                ? (textProp.GetString() ?? string.Empty).Trim()
                : trimmed;

            var language = root.TryGetProperty("language", out var langProp) && langProp.ValueKind == JsonValueKind.String
                ? langProp.GetString()
                : fallbackLanguage;

            double durationSeconds = 0;
            if (root.TryGetProperty("durationSeconds", out var durProp) && durProp.ValueKind == JsonValueKind.Number)
            {
                durationSeconds = durProp.GetDouble();
            }

            var segments = new List<VKTranscriptionSegment>();
            if (root.TryGetProperty("segments", out var segArray) && segArray.ValueKind == JsonValueKind.Array)
            {
                foreach (var seg in segArray.EnumerateArray())
                {
                    var startSec = seg.TryGetProperty("startSeconds", out var sProp) && sProp.ValueKind == JsonValueKind.Number
                        ? sProp.GetDouble()
                        : 0;
                    var endSec = seg.TryGetProperty("endSeconds", out var eProp) && eProp.ValueKind == JsonValueKind.Number
                        ? eProp.GetDouble()
                        : startSec;
                    var segText = seg.TryGetProperty("text", out var tProp) && tProp.ValueKind == JsonValueKind.String
                        ? (tProp.GetString() ?? string.Empty).Trim()
                        : string.Empty;

                    if (!string.IsNullOrEmpty(segText))
                    {
                        segments.Add(new VKTranscriptionSegment
                        {
                            Start = TimeSpan.FromSeconds(Math.Max(0, startSec)),
                            End = TimeSpan.FromSeconds(Math.Max(startSec, endSec)),
                            Text = segText
                        });
                        if (endSec > durationSeconds)
                        {
                            durationSeconds = endSec;
                        }
                    }
                }
            }

            var props = new AdditionalPropertiesDictionary();
            if (!string.IsNullOrWhiteSpace(language))
            {
                props["language"] = language;
            }

            if (segments.Count > 0)
            {
                props["segments"] = segments;
            }

            return new SpeechToTextResponse(text)
            {
                ModelId = modelId,
                StartTime = TimeSpan.Zero,
                EndTime = durationSeconds > 0 ? TimeSpan.FromSeconds(durationSeconds) : null,
                AdditionalProperties = props.Count > 0 ? props : null
            };
        }
        catch (JsonException)
        {
            return new SpeechToTextResponse(trimmed)
            {
                ModelId = modelId
            };
        }
    }

    private static bool TryGetBool(AdditionalPropertiesDictionary props, string key)
        => props.TryGetValue(key, out var val) && val is bool b && b;
}
