using System.Text.Json.Nodes;

namespace VK.Blocks.AI.Cortex.IntegrationTests.Cognition.Intent.Fixtures;

internal static class IntentWirePayloads
{
    public static string GoogleDecisionsResponse(
        bool shouldReply = true,
        double shouldReplyProb = 0.96,
        bool needsRecall = false,
        double needsRecallProb = 0.92,
        bool needsTool = false,
        double needsToolProb = 0.95,
        int inputTokens = 42)
    {
        var answers = new JsonObject
        {
            ["ShouldReply"] = new JsonObject
            {
                ["noul"] = shouldReply ? shouldReplyProb : 1.0 - shouldReplyProb
            },
            ["NeedsRecall"] = new JsonObject
            {
                ["noul"] = needsRecall ? needsRecallProb : 1.0 - needsRecallProb
            },
            ["NeedsTool"] = new JsonObject
            {
                ["noul"] = needsTool ? needsToolProb : 1.0 - needsToolProb
            }
        };

        return GoogleDecisionsRaw(answers, inputTokens);
    }

    public static string GoogleDecisionsRaw(JsonObject answers, int inputTokens = 42)
    {
        var root = new JsonObject
        {
            ["answers"] = answers,
            ["usage"] = new JsonObject
            {
                ["total_input_tokens"] = inputTokens,
                ["total_output_tokens"] = 0
            }
        };

        return root.ToJsonString();
    }

    public static string OpenAIDecisionsRaw(JsonArray answers, int promptTokens = 42)
    {
        var root = new JsonObject
        {
            ["answers"] = answers,
            ["usage"] = new JsonObject
            {
                ["prompt_tokens"] = promptTokens,
                ["total_tokens"] = promptTokens
            }
        };

        return root.ToJsonString();
    }

    public static string GoogleGenerateContentJson(string envelopeJson)
    {
        var root = new JsonObject
        {
            ["candidates"] = new JsonArray
            {
                new JsonObject
                {
                    ["content"] = new JsonObject
                    {
                        ["role"] = "model",
                        ["parts"] = new JsonArray
                        {
                            new JsonObject
                            {
                                ["text"] = envelopeJson
                            }
                        }
                    },
                    ["finishReason"] = "STOP"
                }
            },
            ["usageMetadata"] = new JsonObject
            {
                ["promptTokenCount"] = 12,
                ["candidatesTokenCount"] = 18,
                ["totalTokenCount"] = 30
            }
        };

        return root.ToJsonString();
    }

    public static string OpenAIChatCompletionJson(string envelopeJson, string model = "gpt-6-sol")
    {
        var root = new JsonObject
        {
            ["id"] = "chatcmpl-integration-test",
            ["object"] = "chat.completion",
            ["created"] = 1767225600,
            ["model"] = model,
            ["choices"] = new JsonArray
            {
                new JsonObject
                {
                    ["index"] = 0,
                    ["message"] = new JsonObject
                    {
                        ["role"] = "assistant",
                        ["content"] = envelopeJson
                    },
                    ["finish_reason"] = "stop"
                }
            },
            ["usage"] = new JsonObject
            {
                ["prompt_tokens"] = 12,
                ["completion_tokens"] = 18,
                ["total_tokens"] = 30
            }
        };

        return root.ToJsonString();
    }

    public static string DefaultTurnIntentEnvelopeJson(
        bool shouldReply = true,
        bool needsRecall = false,
        bool needsTool = false,
        string? queryCue = null,
        double shouldReplyConfidence = 0.95,
        double needsRecallConfidence = 0.92,
        double needsToolConfidence = 0.90)
    {
        var intent = new JsonObject
        {
            ["ShouldReply"] = shouldReply,
            ["NeedsRecall"] = needsRecall,
            ["NeedsTool"] = needsTool,
            ["QueryCue"] = queryCue is null ? null : JsonValue.Create(queryCue)
        };

        var confidences = new JsonObject
        {
            ["ShouldReply"] = shouldReplyConfidence,
            ["NeedsRecall"] = needsRecallConfidence,
            ["NeedsTool"] = needsToolConfidence
        };

        var root = new JsonObject
        {
            ["Intent"] = intent,
            ["Confidences"] = confidences
        };

        return root.ToJsonString();
    }

    public static string SampleDomainIntentEnvelopeJson(
        bool shouldReply = true,
        bool needsRecall = true,
        SampleDomainTopic topic = SampleDomainTopic.TechnicalSupport,
        SampleUrgencyLevel urgency = SampleUrgencyLevel.High,
        string? routingProfile = "deep-support",
        string? queryCue = "resolved standalone query")
    {
        var intent = new JsonObject
        {
            ["ShouldReply"] = shouldReply,
            ["NeedsRecall"] = needsRecall,
            ["Topic"] = (int)topic,
            ["Urgency"] = (int)urgency,
            ["RoutingProfile"] = routingProfile is null ? null : JsonValue.Create(routingProfile),
            ["QueryCue"] = queryCue is null ? null : JsonValue.Create(queryCue)
        };

        var confidences = new JsonObject
        {
            ["ShouldReply"] = 0.95,
            ["NeedsRecall"] = 0.91,
            ["Topic"] = 0.89,
            ["Urgency"] = 0.85
        };

        return new JsonObject
        {
            ["Intent"] = intent,
            ["Confidences"] = confidences
        }.ToJsonString();
    }
}
