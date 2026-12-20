using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using VK.Blocks.AI.Cortex.IntegrationTests.Common;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI.Cortex.IntegrationTests.Cognition.Intent.Fixtures;
using VK.Blocks.AI.Synapse;

namespace VK.Blocks.AI.Cortex.IntegrationTests.Cognition.Intent;

[Trait("Category", "Integration")]
public sealed class ProviderDecisionsWireTests
{
    [Fact]
    public async Task EvaluateAsync_WithGoogleProvider_SendsV1BetaDecisionsPayloadAndParsesAnswersAndUsage()
    {
        await using var host = IntentPipelineTestHost<SampleDomainIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = VKAIModelIds.Google.GeminiDecision1
            },
            defaultProvider: "google");

        var answers = new JsonObject
        {
            ["ShouldReply"] = new JsonObject { ["noul"] = 0.96 },
            ["NeedsRecall"] = new JsonObject { ["noul"] = 0.12 },
            ["Topic"] = new JsonObject
            {
                ["choice"] = nameof(SampleDomainTopic.Billing),
                ["probabilities"] = new JsonObject
                {
                    [nameof(SampleDomainTopic.General)] = 0.05,
                    [nameof(SampleDomainTopic.Billing)] = 0.88,
                    [nameof(SampleDomainTopic.TechnicalSupport)] = 0.07
                }
            },
            ["Urgency"] = new JsonObject
            {
                ["score"] = 1.0,
                ["probabilities"] = new JsonArray(0.15, 0.78, 0.07),
                ["confidence"] = 0.78
            }
        };

        host.HttpHandler.OnPathContains(
            "/v1beta/decisions",
            _ => VKRecordingHttpMessageHandler.JsonResponse(IntentWirePayloads.GoogleDecisionsRaw(answers, inputTokens: 64)));

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<SampleDomainIntent>("Where is my invoice?");

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Value.Topic.Should().Be(SampleDomainTopic.Billing);
        value.Value.Urgency.Should().Be(SampleUrgencyLevel.Medium);

        host.HttpHandler.Requests.Should().HaveCount(1);
        var req = host.HttpHandler.Requests[0];
        req.RequestUri.AbsolutePath.Should().Be("/v1beta/decisions");
        req.GetHeaderValue("x-goog-api-key").Should().Be(scope.ServiceProvider.GetRequiredService<IConfiguration>()[TestGoogleApiKey.ConfigKey]);

        using var doc = JsonDocument.Parse(req.Body!);
        var questions = doc.RootElement.GetProperty("questions");
        questions.ValueKind.Should().Be(JsonValueKind.Object);
        questions.GetProperty("ShouldReply").GetProperty("type").GetString().Should().Be("noul");
        questions.GetProperty("Topic").GetProperty("type").GetString().Should().Be("choice");
        questions.GetProperty("Topic").GetProperty("criteria").GetProperty(nameof(SampleDomainTopic.Billing)).GetString()
            .Should().NotBeNullOrWhiteSpace();
        questions.GetProperty("Urgency").GetProperty("type").GetString().Should().Be("score");
        questions.GetProperty("Urgency").GetProperty("criteria").ValueKind.Should().Be(JsonValueKind.Array);
        questions.GetProperty("Urgency").GetProperty("criteria").GetArrayLength().Should().Be(3);
    }

    [Fact]
    public async Task EvaluateAsync_WithOpenAIProvider_SendsV1DecisionsPayloadAndParsesAnswersAndUsage()
    {
        var openAIConnections = new[]
        {
            new VKAIConnection
            {
                Id = "openai-decisions",
                Name = "OpenAI Decisions",
                Provider = VKAIProviderType.OpenAI,
                ModelId = VKAIModelIds.OpenAI.Gpt6Luna,
                Endpoint = "https://openai.test/v1",
                Enabled = true
            }
        };

        await using var host = IntentPipelineTestHost<SampleDomainIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = VKAIModelIds.OpenAI.Gpt6Luna
            },
            synapseConnections: openAIConnections,
            defaultProvider: "openai");

        var answers = new JsonArray
        {
            new JsonObject { ["name"] = "ShouldReply", ["probability"] = 0.95 },
            new JsonObject { ["name"] = "NeedsRecall", ["probability"] = 0.10 },
            new JsonObject
            {
                ["name"] = "Topic",
                ["choice"] = nameof(SampleDomainTopic.Billing),
                ["probabilities"] = new JsonObject
                {
                    [nameof(SampleDomainTopic.General)] = 0.05,
                    [nameof(SampleDomainTopic.Billing)] = 0.90,
                    [nameof(SampleDomainTopic.TechnicalSupport)] = 0.05
                }
            },
            new JsonObject
            {
                ["name"] = "Urgency",
                ["score"] = 0.1,
                ["confidence"] = 0.84
            }
        };

        host.HttpHandler.OnPathContains(
            "/v1/decisions",
            _ => VKRecordingHttpMessageHandler.JsonResponse(IntentWirePayloads.OpenAIDecisionsRaw(answers, promptTokens: 58)));

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<SampleDomainIntent>("Can I download my receipt?");

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Value.ShouldReply.Should().BeTrue();
        value.Value.NeedsRecall.Should().BeFalse();
        value.Value.Topic.Should().Be(SampleDomainTopic.Billing);
        value.Value.Urgency.Should().Be(SampleUrgencyLevel.Low);

        host.HttpHandler.Requests.Should().HaveCount(1);
        var req = host.HttpHandler.Requests[0];
        req.RequestUri.AbsolutePath.Should().Be("/v1/decisions");
        req.GetHeaderValue("Authorization").Should().Be("Bearer test-openai-key");
        req.GetHeaderValue("OpenAI-Organization").Should().Be("org-test");
        req.GetHeaderValue("OpenAI-Project").Should().Be("proj-test");

        using var doc = JsonDocument.Parse(req.Body!);
        doc.RootElement.GetProperty("model").GetString().Should().Be(VKAIModelIds.OpenAI.Gpt6Luna);

        var questions = doc.RootElement.GetProperty("questions");
        questions.ValueKind.Should().Be(JsonValueKind.Array);
        var shouldReplyQ = questions.EnumerateArray().Single(static q => q.GetProperty("name").GetString() == "ShouldReply");
        shouldReplyQ.GetProperty("type").GetString().Should().Be("predicate");
        shouldReplyQ.TryGetProperty("condition", out _).Should().BeTrue();

        var topicQ = questions.EnumerateArray().Single(static q => q.GetProperty("name").GetString() == "Topic");
        topicQ.GetProperty("type").GetString().Should().Be("choice");
        topicQ.TryGetProperty("rubric", out _).Should().BeTrue();
        topicQ.GetProperty("choices").GetArrayLength().Should().Be(3);
    }

    [Fact]
    public async Task EvaluateAsync_WithOpenAIProviderRateLimited429_MapsRetryAfterErrorAndFailsOpenAtRouter()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = VKAIModelIds.OpenAI.Gpt6Luna
            },
            includeSynapse: false,
            defaultProvider: "openai");

        host.HttpHandler.OnPathContains(
            "/v1/decisions",
            _ => VKRecordingHttpMessageHandler.JsonResponse(
                "{\"error\":\"rate_limited\"}",
                HttpStatusCode.TooManyRequests,
                new Dictionary<string, string> { ["Retry-After"] = "3" }));

        await using var scope = host.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<IVKDecisionEngine>();

        var directResult = await engine.EvaluateAsync(new VKDecisionRequest
        {
            Input = "Hello",
            ModelId = VKAIModelIds.OpenAI.Gpt6Luna,
            Questions =
            [
                new VKDecisionQuestion
                {
                    Name = "ShouldReply",
                    Type = VKDecisionQuestionType.YesNo,
                    Instructions = "Reply?"
                }
            ]
        });

        directResult.Should().BeFailure(VKAIErrors.RateLimited().Code);
        directResult.FirstError.Metadata.Should().ContainKey("RetryAfterMs");

        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();
        var routerResult = await router.EvaluateAsync<VKDefaultTurnIntent>("Hello");

        routerResult.Should().BeSuccess();
        var routerValue = routerResult.Value!;
        routerValue.Source.Should().Be("Fallback.DecisionsFailure");
        routerValue.UsedFallback.Should().BeTrue();
    }
}
