using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Google.Common.Shared;

/// <summary>
/// Direct HTTP wire client for Google Gemini's native Decisions API (<c>POST /v1beta/decisions</c>).
/// Uses <see cref="JsonObject"/> and <see cref="JsonDocument"/> to avoid reflection-based serialization (<c>VK0004</c>).
/// </summary>
internal static class GoogleDecisionClient
{

    internal static async ValueTask<VKResult<VKDecisionResponse>> EvaluateAsync(
        VKAIMEAIProviderSettings options,
        HttpClient httpClient,
        VKDecisionRequest request,
        TimeProvider timeProvider,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(httpClient);
        VKGuard.NotNull(request);
        VKGuard.NotNull(timeProvider);

        string modelId = request.ModelId ?? options.DecisionModelId ?? VKAIModelIds.Google.GeminiDecision1;
        string cleanModel = modelId.Replace("models/", string.Empty, StringComparison.OrdinalIgnoreCase);

        Uri requestUri = BuildEndpointUri(options.Endpoint);
        string payload = BuildRequestJson(cleanModel, request);

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, requestUri)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };

        string? apiKey = options.ApiKey?.Reveal();
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            httpRequest.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
        }

        using HttpResponseMessage response = await httpClient
            .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        string responseBody = await response.Content
            .ReadAsStringAsync(cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            string? rawRetryAfterMs = response.Headers.TryGetValues("retry-after-ms", out IEnumerable<string>? msValues)
                ? msValues.FirstOrDefault()
                : null;
            TimeSpan? retryAfter = GoogleProviderAdapter.ExtractRetryAfter(
                response.Headers.RetryAfter,
                rawRetryAfterMs,
                timeProvider);

            return VKResult.Failure<VKDecisionResponse>(
                GoogleProviderAdapter.MapStatusCode((int)response.StatusCode, responseBody, retryAfter));
        }

        return ParseResponse(responseBody, cleanModel, request.Questions);
    }

    private static Uri BuildEndpointUri(string? configuredEndpoint)
    {
        string baseUrl = string.IsNullOrWhiteSpace(configuredEndpoint)
            ? GoogleProviderConstants.DefaultBaseEndpoint
            : configuredEndpoint.Trim().TrimEnd('/');

        if (baseUrl.EndsWith("/v1beta", StringComparison.OrdinalIgnoreCase) ||
            baseUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            return new Uri($"{baseUrl}/decisions", UriKind.Absolute);
        }

        return new Uri($"{baseUrl}{GoogleProviderConstants.DecisionsPath}", UriKind.Absolute);
    }

    private static string BuildRequestJson(string modelId, VKDecisionRequest request)
    {
        var questionsObj = new JsonObject();
        foreach (VKDecisionQuestion question in request.Questions)
        {
            var qObj = new JsonObject
            {
                ["type"] = question.Type switch
                {
                    VKDecisionQuestionType.YesNo => "noul",
                    VKDecisionQuestionType.Choice => "choice",
                    VKDecisionQuestionType.Score => "score",
                    _ => "noul"
                },
                ["instructions"] = question.Instructions
            };

            if (question.Type == VKDecisionQuestionType.Choice && question.Choices.Count > 0)
            {
                var criteriaObj = new JsonObject();
                foreach (VKDecisionChoiceOption option in question.Choices)
                {
                    criteriaObj[option.Key] = option.Description;
                }

                qObj["criteria"] = criteriaObj;
            }
            else if (question.Type == VKDecisionQuestionType.Score && question.Choices.Count > 0)
            {
                var criteriaArray = new JsonArray();
                foreach (VKDecisionChoiceOption option in question.Choices)
                {
                    string label = string.IsNullOrWhiteSpace(option.Description)
                        ? option.Key
                        : $"{option.Key}: {option.Description}";
                    criteriaArray.Add(label);
                }

                qObj["criteria"] = criteriaArray;
            }

            questionsObj[question.Name] = qObj;
        }

        var root = new JsonObject
        {
            ["model"] = modelId,
            ["input"] = request.Input,
            ["questions"] = questionsObj
        };

        return root.ToJsonString();
    }

    private static VKResult<VKDecisionResponse> ParseResponse(
        string responseBody,
        string modelId,
        IReadOnlyList<VKDecisionQuestion> questions)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return VKResult.Failure<VKDecisionResponse>(VKAIErrors.ProviderError);
        }

        using JsonDocument document = JsonDocument.Parse(responseBody);
        JsonElement root = document.RootElement;

        var questionLookup = new Dictionary<string, VKDecisionQuestion>(StringComparer.Ordinal);
        foreach (VKDecisionQuestion question in questions)
        {
            questionLookup[question.Name] = question;
        }

        var answers = new Dictionary<string, VKDecisionAnswer>(StringComparer.Ordinal);
        if (root.TryGetProperty("answers", out JsonElement answersEl) && answersEl.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty prop in answersEl.EnumerateObject())
            {
                questionLookup.TryGetValue(prop.Name, out VKDecisionQuestion? q);
                VKDecisionQuestionType questionType = q?.Type ?? ParseType(prop.Value);

                answers[prop.Name] = ParseAnswer(prop.Name, questionType, prop.Value, q);
            }
        }

        VKAITokenUsage? usage = null;
        if (root.TryGetProperty("usage", out JsonElement usageEl) && usageEl.ValueKind == JsonValueKind.Object)
        {
            int inputTokens = TryGetInt32(usageEl, "total_input_tokens") ?? TryGetInt32(usageEl, "prompt_tokens") ?? 0;
            int outputTokens = TryGetInt32(usageEl, "total_output_tokens") ?? 0;
            usage = new VKAITokenUsage
            {
                InputTokens = inputTokens,
                OutputTokens = outputTokens
            };
        }

        return VKResult.Success(new VKDecisionResponse
        {
            Answers = answers,
            ModelId = modelId,
            Usage = usage
        });
    }

    private static VKDecisionAnswer ParseAnswer(
        string name,
        VKDecisionQuestionType type,
        JsonElement element,
        VKDecisionQuestion? question)
    {
        double? noul = TryGetDouble(element, "noul");
        double? rawScore = TryGetDouble(element, "score") ?? noul;
        string? choice = TryGetString(element, "choice");
        Dictionary<string, double>? probabilities = ParseProbabilities(element, question);

        double? score = rawScore;
        if (type == VKDecisionQuestionType.Score && rawScore.HasValue)
        {
            int levelCount = question?.Choices.Count is >= 2
                ? question.Choices.Count
                : probabilities?.Count ?? 0;
            if (levelCount >= 2)
            {
                score = Math.Clamp(rawScore.Value / (levelCount - 1), 0.0, 1.0);
            }
        }

        double? explicitConfidence = TryGetDouble(element, "confidence");
        double confidence = explicitConfidence ?? type switch
        {
            VKDecisionQuestionType.YesNo when noul.HasValue => Math.Max(noul.Value, 1.0 - noul.Value),
            VKDecisionQuestionType.Choice or VKDecisionQuestionType.Score when probabilities is { Count: > 0 } => probabilities.Values.Max(),
            _ => 1.0
        };

        bool? yesNo = type == VKDecisionQuestionType.YesNo && noul.HasValue
            ? noul.Value >= 0.5
            : null;

        return new VKDecisionAnswer
        {
            Name = name,
            Type = type,
            YesNo = yesNo,
            Choice = choice,
            Score = score,
            Confidence = Math.Clamp(confidence, 0.0, 1.0),
            Probabilities = probabilities
        };
    }

    private static Dictionary<string, double>? ParseProbabilities(JsonElement element, VKDecisionQuestion? question)
    {
        if (!element.TryGetProperty("probabilities", out JsonElement probsEl))
        {
            return null;
        }

        if (probsEl.ValueKind == JsonValueKind.Object)
        {
            var result = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (JsonProperty prop in probsEl.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetDouble(out double value))
                {
                    result[prop.Name] = value;
                }
            }

            return result;
        }

        if (probsEl.ValueKind == JsonValueKind.Array)
        {
            var result = new Dictionary<string, double>(StringComparer.Ordinal);
            int index = 0;
            foreach (JsonElement item in probsEl.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out double value))
                {
                    string key = question is not null && index < question.Choices.Count
                        ? question.Choices[index].Key
                        : index.ToString(CultureInfo.InvariantCulture);
                    result[key] = value;
                }

                index++;
            }

            return result;
        }

        return null;
    }

    private static VKDecisionQuestionType ParseType(JsonElement element)
    {
        string? rawType = TryGetString(element, "type");
        return rawType?.ToLowerInvariant() switch
        {
            "choice" => VKDecisionQuestionType.Choice,
            "score" => VKDecisionQuestionType.Score,
            _ => VKDecisionQuestionType.YesNo
        };
    }

    private static string? TryGetString(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out JsonElement prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static double? TryGetDouble(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out JsonElement prop))
        {
            return null;
        }

        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out double value))
        {
            return value;
        }

        if (prop.ValueKind == JsonValueKind.String &&
            double.TryParse(prop.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
        {
            return parsed;
        }

        return null;
    }

    private static int? TryGetInt32(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out JsonElement prop) &&
           prop.ValueKind == JsonValueKind.Number &&
           prop.TryGetInt32(out int value)
            ? value
            : null;
}
