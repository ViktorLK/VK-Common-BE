using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.OpenAI.Common.Shared;

/// <summary>
/// Direct HTTP wire client for OpenAI's native Decisions API (<c>POST /v1/decisions</c>).
/// Uses <see cref="JsonObject"/> and <see cref="JsonDocument"/> to avoid reflection-based serialization (<c>VK0004</c>).
/// </summary>
internal static class OpenAIDecisionClient
{
    private const string DefaultBaseEndpoint = "https://api.openai.com";
    private const string DecisionsPath = "/v1/decisions";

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

        string rawModelId = request.ModelId ?? options.DecisionModelId ?? VKAIModelIds.OpenAI.Gpt6Luna;
        string modelId = options.ResolveModelOrDeployment(rawModelId) ?? rawModelId;

        Uri requestUri = BuildEndpointUri(options.Endpoint);
        string payload = BuildRequestJson(modelId, request);

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, requestUri)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };

        string? apiKey = options.ApiKey?.Reveal();
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        if (!string.IsNullOrWhiteSpace(options.OrganizationId))
        {
            httpRequest.Headers.TryAddWithoutValidation("OpenAI-Organization", options.OrganizationId);
        }

        if (!string.IsNullOrWhiteSpace(options.ProjectId))
        {
            httpRequest.Headers.TryAddWithoutValidation("OpenAI-Project", options.ProjectId);
        }

        using HttpResponseMessage response = await httpClient
            .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        string responseBody = await response.Content
            .ReadAsStringAsync(cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            TimeSpan? retryAfter = ExtractRetryAfter(response.Headers, timeProvider);
            return VKResult.Failure<VKDecisionResponse>(
                MapStatusCode((int)response.StatusCode, responseBody, retryAfter));
        }

        return ParseResponse(responseBody, modelId, request.Questions);
    }

    private static Uri BuildEndpointUri(string? configuredEndpoint)
    {
        string baseUrl = string.IsNullOrWhiteSpace(configuredEndpoint)
            ? DefaultBaseEndpoint
            : configuredEndpoint.Trim().TrimEnd('/');

        if (baseUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            return new Uri($"{baseUrl}/decisions", UriKind.Absolute);
        }

        return new Uri($"{baseUrl}{DecisionsPath}", UriKind.Absolute);
    }

    private static string BuildRequestJson(string modelId, VKDecisionRequest request)
    {
        var questionsArray = new JsonArray();
        foreach (VKDecisionQuestion question in request.Questions)
        {
            var qObj = new JsonObject
            {
                ["name"] = question.Name,
                ["type"] = question.Type switch
                {
                    VKDecisionQuestionType.YesNo => "predicate",
                    VKDecisionQuestionType.Choice => "choice",
                    VKDecisionQuestionType.Score => "score",
                    _ => "predicate"
                }
            };

            if (question.Type == VKDecisionQuestionType.YesNo)
            {
                qObj["condition"] = question.Instructions;
            }
            else
            {
                qObj["rubric"] = question.Instructions;
            }

            if (question.Type == VKDecisionQuestionType.Choice && question.Choices.Count > 0)
            {
                var choicesArray = new JsonArray();
                foreach (VKDecisionChoiceOption option in question.Choices)
                {
                    choicesArray.Add(new JsonObject
                    {
                        ["key"] = option.Key,
                        ["description"] = option.Description
                    });
                }

                qObj["choices"] = choicesArray;
            }

            questionsArray.Add(qObj);
        }

        var root = new JsonObject
        {
            ["model"] = modelId,
            ["input"] = request.Input,
            ["questions"] = questionsArray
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
        if (root.TryGetProperty("answers", out JsonElement answersEl) && answersEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in answersEl.EnumerateArray())
            {
                string? name = TryGetString(item, "name");
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                VKDecisionQuestionType questionType = questionLookup.TryGetValue(name, out VKDecisionQuestion? q)
                    ? q.Type
                    : ParseType(item);

                answers[name] = ParseAnswer(name, questionType, item);
            }
        }

        VKAITokenUsage? usage = null;
        if (root.TryGetProperty("usage", out JsonElement usageEl) && usageEl.ValueKind == JsonValueKind.Object)
        {
            int inputTokens = TryGetInt32(usageEl, "prompt_tokens") ?? 0;
            int totalTokens = TryGetInt32(usageEl, "total_tokens") ?? inputTokens;
            usage = new VKAITokenUsage
            {
                InputTokens = inputTokens,
                OutputTokens = Math.Max(0, totalTokens - inputTokens)
            };
        }

        return VKResult.Success(new VKDecisionResponse
        {
            Answers = answers,
            ModelId = modelId,
            Usage = usage
        });
    }

    private static VKDecisionAnswer ParseAnswer(string name, VKDecisionQuestionType type, JsonElement element)
    {
        double? probability = TryGetDouble(element, "probability");
        double? score = TryGetDouble(element, "score") ?? probability;
        string? choice = TryGetString(element, "choice");
        Dictionary<string, double>? probabilities = ParseProbabilities(element);

        double? explicitConfidence = TryGetDouble(element, "confidence");
        double confidence = explicitConfidence ?? type switch
        {
            VKDecisionQuestionType.YesNo when probability.HasValue => Math.Max(probability.Value, 1.0 - probability.Value),
            VKDecisionQuestionType.Choice when probabilities is { Count: > 0 } => probabilities.Values.Max(),
            _ => 1.0
        };

        bool? yesNo = type == VKDecisionQuestionType.YesNo && probability.HasValue
            ? probability.Value >= 0.5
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

    private static Dictionary<string, double>? ParseProbabilities(JsonElement element)
    {
        if (!element.TryGetProperty("probabilities", out JsonElement probsEl) ||
            probsEl.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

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

    private static VKError MapStatusCode(int statusCode, string message, TimeSpan? retryAfter)
    {
        return statusCode switch
        {
            (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden => VKAIErrors.AuthenticationFailed,
            (int)HttpStatusCode.TooManyRequests => VKAIErrors.RateLimited(retryAfter),
            (int)HttpStatusCode.RequestTimeout => VKAIErrors.Timeout,
            (int)HttpStatusCode.NotFound => VKAIErrors.InvalidModel,
            (int)HttpStatusCode.BadRequest when IsContextWindowExceeded(message) => VKAIErrors.ContextWindowExceeded,
            (int)HttpStatusCode.BadRequest => VKAIErrors.InvalidRequest(message),
            (int)HttpStatusCode.GatewayTimeout => VKAIErrors.OutcomeUnknown,
            >= (int)HttpStatusCode.InternalServerError => VKAIErrors.ServiceUnavailable,
            _ => VKAIErrors.ProviderError
        };
    }

    private static bool IsContextWindowExceeded(string? message)
        => !string.IsNullOrWhiteSpace(message) &&
           (message.Contains("context_length_exceeded", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("maximum context length", StringComparison.OrdinalIgnoreCase));

    private static TimeSpan? ExtractRetryAfter(HttpResponseHeaders headers, TimeProvider timeProvider)
    {
        if (headers.RetryAfter is { } retryAfter)
        {
            if (retryAfter.Delta is { } delta && delta > TimeSpan.Zero)
            {
                return delta;
            }

            if (retryAfter.Date is { } date)
            {
                TimeSpan diff = date - timeProvider.GetUtcNow();
                if (diff > TimeSpan.Zero)
                {
                    return diff;
                }
            }
        }

        if (headers.TryGetValues("retry-after-ms", out IEnumerable<string>? values))
        {
            string? rawMs = values.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(rawMs) &&
                double.TryParse(rawMs, NumberStyles.Float, CultureInfo.InvariantCulture, out double ms) &&
                double.IsFinite(ms) &&
                ms > 0)
            {
                return TimeSpan.FromMilliseconds(ms);
            }
        }

        return null;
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
