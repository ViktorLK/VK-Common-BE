using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex;
using VK.Blocks.AI.Eidos;
using VK.Blocks.AI.MEAI;
using VK.Blocks.AI.MEAI.Google;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;
using VK.Blocks.Resilience;
using Xunit.Abstractions;

namespace VK.Blocks.AI.Cortex.LiveSmokeTests.Cognition.Intent;

[Trait("Category", "LiveSmoke")]
public sealed class LiveDecisionsWireSmokeTests(ITestOutputHelper output)
{
    private const string GoogleApiKeyEnvVar = "VK_LIVE_GOOGLE_API_KEY";
    private const string GoogleModelEnvVar = "VK_LIVE_GOOGLE_DECISION_MODEL";
    private const string GoogleGenerationModelEnvVar = "VK_LIVE_GOOGLE_GENERATION_MODEL";
    private const string GoogleEndpointEnvVar = "VK_LIVE_GOOGLE_ENDPOINT";

    private readonly ITestOutputHelper _output = VKGuard.NotNull(output);
    private readonly VKLiveConfiguration _liveConfig = VKLiveConfiguration.Load();

    [Fact]
    public async Task EvaluateAsync_LiveGoogleDecisionsWire_ReturnsSuccessWithParsedAnswers()
    {
        var apiKey = _liveConfig.Require("LiveSmoke:Google:ApiKey", GoogleApiKeyEnvVar);
        var modelId = _liveConfig.GetOptional("LiveSmoke:Google:DecisionModelId", GoogleModelEnvVar) ?? VKAIModelIds.Google.GeminiDecision1;
        var endpoint = _liveConfig.GetOptional("LiveSmoke:Google:Endpoint", GoogleEndpointEnvVar);

        await using var sp = BuildLiveServiceProvider(
            new VKAIMEAIProviderSettings
            {
                Provider = VKAIProviderType.Google,
                ApiKey = new VKSensitiveString(apiKey),
                Endpoint = endpoint,
                DecisionModelId = modelId
            },
            modelId);

        await using var scope = sp.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("Hello, can you help me check my order status?");

        result.Should().BeSuccess();
        var value = result.Value!;
        _output.WriteLine(
            $"Intent => Source={value.Source}, ShouldReply={value.Value.ShouldReply}, NeedsRecall={value.Value.NeedsRecall}, NeedsTool={value.Value.NeedsTool}, UsedFallback={value.UsedFallback}, ElapsedMs={value.ElapsedMs:0.0}");
        foreach (var (field, confidence) in value.FieldConfidences)
        {
            _output.WriteLine($"  Confidence[{field}] = {confidence:0.###}");
        }

        value.Source.Should().Be("Decisions");
        value.FieldConfidences.Should().ContainKeys(
            nameof(VKDefaultTurnIntent.ShouldReply),
            nameof(VKDefaultTurnIntent.NeedsRecall),
            nameof(VKDefaultTurnIntent.NeedsTool));
        value.FieldConfidences.Values.Should().OnlyContain(static c => c >= 0.0 && c <= 1.0);
    }

    [Fact]
    public async Task EvaluateAsync_LiveGoogleDecisionsAllQuestionTypes_ParsesYesNoChoiceAndScore()
    {
        var apiKey = _liveConfig.Require("LiveSmoke:Google:ApiKey", GoogleApiKeyEnvVar);
        var modelId = _liveConfig.GetOptional("LiveSmoke:Google:DecisionModelId", GoogleModelEnvVar) ?? VKAIModelIds.Google.GeminiDecision1;
        var endpoint = _liveConfig.GetOptional("LiveSmoke:Google:Endpoint", GoogleEndpointEnvVar);

        await using var sp = BuildLiveServiceProvider(
            new VKAIMEAIProviderSettings
            {
                Provider = VKAIProviderType.Google,
                ApiKey = new VKSensitiveString(apiKey),
                Endpoint = endpoint,
                DecisionModelId = modelId
            },
            modelId);

        await using var scope = sp.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<IVKDecisionEngine>();

        var request = new VKDecisionRequest
        {
            Input = "The blue mug I ordered on Monday arrived cracked on Wednesday. Please replace it immediately!",
            ModelId = modelId,
            Questions =
            [
                new VKDecisionQuestion
                {
                    Name = "is_damaged",
                    Type = VKDecisionQuestionType.YesNo,
                    Instructions = "Did the item arrive damaged?"
                },
                new VKDecisionQuestion
                {
                    Name = "department",
                    Type = VKDecisionQuestionType.Choice,
                    Instructions = "Which department should handle this customer ticket?",
                    Choices =
                    [
                        new VKDecisionChoiceOption { Key = "billing", Description = "Invoices, refunds, or payment charges." },
                        new VKDecisionChoiceOption { Key = "returns", Description = "Damaged items, returns, or replacements." },
                        new VKDecisionChoiceOption { Key = "tech_support", Description = "Technical issues or bugs." }
                    ]
                },
                new VKDecisionQuestion
                {
                    Name = "urgency",
                    Type = VKDecisionQuestionType.Score,
                    Instructions = "How urgent is this customer issue?",
                    Choices =
                    [
                        new VKDecisionChoiceOption { Key = "Low", Description = "Routine inquiry with no immediate deadline." },
                        new VKDecisionChoiceOption { Key = "Medium", Description = "Standard issue needing timely follow-up." },
                        new VKDecisionChoiceOption { Key = "High", Description = "Urgent damaged-order or immediate replacement request." }
                    ]
                }
            ]
        };

        var result = await engine.EvaluateAsync(request);

        result.Should().BeSuccess();
        var response = result.Value!;
        response.Answers.Should().ContainKeys("is_damaged", "department", "urgency");

        var damaged = response.Answers["is_damaged"];
        damaged.YesNo.Should().NotBeNull();
        damaged.Confidence.Should().BeInRange(0.0, 1.0);

        var department = response.Answers["department"];
        department.Choice.Should().NotBeNullOrWhiteSpace();
        department.Confidence.Should().BeInRange(0.0, 1.0);

        var urgency = response.Answers["urgency"];
        urgency.Score.Should().NotBeNull();
        urgency.Confidence.Should().BeInRange(0.0, 1.0);

        _output.WriteLine($"Model={response.ModelId}, InputTokens={response.Usage?.InputTokens}, OutputTokens={response.Usage?.OutputTokens}");
        foreach (var (key, ans) in response.Answers)
        {
            _output.WriteLine(
                $"  Answer[{key}] => Type={ans.Type}, YesNo={ans.YesNo}, Choice={ans.Choice}, Score={ans.Score}, Confidence={ans.Confidence:0.###}");
        }
    }

    [Fact]
    public async Task EvaluateAsync_LiveGoogleTwoSpeedStage2_GeneratesQueryCueViaEidosStructuredOutput()
    {
        var apiKey = _liveConfig.Require("LiveSmoke:Google:ApiKey", GoogleApiKeyEnvVar);
        var decisionModelId = _liveConfig.GetOptional("LiveSmoke:Google:DecisionModelId", GoogleModelEnvVar) ?? VKAIModelIds.Google.GeminiDecision1;
        var generationModelId = _liveConfig.GetOptional("LiveSmoke:Google:GenerationModelId", GoogleGenerationModelEnvVar) ?? VKAIModelIds.Google.Gemini38Flash;
        var endpoint = _liveConfig.GetOptional("LiveSmoke:Google:Endpoint", GoogleEndpointEnvVar);

        await using var sp = BuildLiveServiceProvider(
            new VKAIMEAIProviderSettings
            {
                Provider = VKAIProviderType.Google,
                ApiKey = new VKSensitiveString(apiKey),
                Endpoint = endpoint,
                DecisionModelId = decisionModelId,
                ChatModelId = generationModelId
            },
            decisionModelId,
            generationModelId);

        await using var scope = sp.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var args = new VKIntentArgs
        {
            RecentHistory =
            [
                VKChatMessage.FromText(VKChatRole.User, "Earlier we discussed Project Phoenix Q3 launch budget and API rotation schedule."),
                VKChatMessage.FromText(VKChatRole.Assistant, "Yes, I noted the Project Phoenix Q3 launch budget and rotation schedule in our notes.")
            ]
        };

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>(
            "In our earlier discussion, what did we decide about the Project Phoenix Q3 launch budget?",
            args);

        result.Should().BeSuccess();
        var value = result.Value!;
        _output.WriteLine(
            $"TwoSpeed => Source={value.Source}, ShouldReply={value.Value.ShouldReply}, NeedsRecall={value.Value.NeedsRecall}, NeedsTool={value.Value.NeedsTool}, QueryCue='{value.Value.QueryCue}', UsedFallback={value.UsedFallback}, ElapsedMs={value.ElapsedMs:0.0}");
        foreach (var (field, confidence) in value.FieldConfidences)
        {
            _output.WriteLine($"  Confidence[{field}] = {confidence:0.###}");
        }

        value.Source.Should().Be("Decisions");
        value.UsedFallback.Should().BeFalse();
        value.Value.ShouldReply.Should().BeTrue();
        value.Value.NeedsRecall.Should().BeTrue();
        value.Value.QueryCue.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task EvaluateAsync_LiveGoogleTwoSpeed_ShortTimeout_FallsBackGracefully()
    {
        var apiKey = _liveConfig.Require("LiveSmoke:Google:ApiKey", GoogleApiKeyEnvVar);
        var decisionModelId = _liveConfig.GetOptional("LiveSmoke:Google:DecisionModelId", GoogleModelEnvVar) ?? VKAIModelIds.Google.GeminiDecision1;
        var endpoint = _liveConfig.GetOptional("LiveSmoke:Google:Endpoint", GoogleEndpointEnvVar);

        await using var sp = BuildLiveServiceProvider(
            new VKAIMEAIProviderSettings
            {
                Provider = VKAIProviderType.Google,
                ApiKey = new VKSensitiveString(apiKey),
                Endpoint = endpoint,
                DecisionModelId = decisionModelId
            },
            decisionModelId,
            extractionTimeoutMs: 1);

        await using var scope = sp.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("Hello, can you help me check my order status?");

        result.Should().BeSuccess();
        result.Value!.UsedFallback.Should().BeTrue();
    }

    private ServiceProvider BuildLiveServiceProvider(
        VKAIMEAIProviderSettings settings,
        string decisionModelId,
        string? generationModelId = null,
        int extractionTimeoutMs = 45_000)
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddProvider(new VKTestOutputLoggerProvider(_output)));
        services.AddSingleton<IConfiguration>(configuration);

        services.AddVKCoreBlock(configuration);
        services.AddVKResilienceBlock(configuration);
        services.AddVKAIBlock(configuration, o => o with { TurnDeadline = TimeSpan.FromSeconds(60) })
            .AddVKAIDefaultFeatures();

        services.AddVKAIMEAIBlock(configuration, o => o with
        {
            DefaultProvider = "live",
            ProviderSettings = new Dictionary<string, VKAIMEAIProviderSettings>(StringComparer.OrdinalIgnoreCase)
            {
                ["live"] = settings
            },
            TransportResilience = new VKAIMEAITransportResilienceOptions
            {
                MaxRetries = 0,
                AttemptTimeout = TimeSpan.FromSeconds(45),
                AllowNoOpResilience = true
            }
        })
        .AddGoogle();

        services.AddVKAIEidosBlock(configuration);
        services.AddVKAIPsycheBlock(configuration);
        services.AddVKAICortexBlock(configuration)
            .AddVKIntent<VKDefaultTurnIntent>(o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = decisionModelId,
                GenerationModelId = generationModelId,
                ExtractionTimeoutMs = extractionTimeoutMs
            });

        return services.BuildServiceProvider();
    }
}
