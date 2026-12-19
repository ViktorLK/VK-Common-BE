using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex;
using VK.Blocks.AI.Cortex.Evals.Cognition.Intent.Fixtures;
using VK.Blocks.AI.Cortex.Evals.Cognition.Intent.Models;
using VK.Blocks.AI.MEAI;
using VK.Blocks.AI.MEAI.Google;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;
using VK.Blocks.Resilience;
using Xunit.Abstractions;

namespace VK.Blocks.AI.Cortex.Evals.Cognition.Intent;

[Trait("Category", "Eval")]
public sealed class DefaultTurnIntentEvalTests(ITestOutputHelper output)
{
    private const string GoogleApiKeyEnvVar = "VK_EVAL_GOOGLE_API_KEY";
    private const string GoogleModelEnvVar = "VK_EVAL_GOOGLE_DECISION_MODEL";
    private const string GoogleEndpointEnvVar = "VK_EVAL_GOOGLE_ENDPOINT";

    private readonly ITestOutputHelper _output = VKGuard.NotNull(output);
    private readonly VKLiveConfiguration _evalConfig = VKLiveConfiguration.Load(filePrefix: "appsettings.Eval");

    [Fact]
    public async Task EvaluateAsync_DefaultTurnIntentDataset_MeetsAccuracyThresholds()
    {
        var apiKey = _evalConfig.Require("AI:MEAI:ProviderSettings:google:ApiKey", GoogleApiKeyEnvVar);
        var modelId = _evalConfig.GetOptional("AI:MEAI:ProviderSettings:google:DecisionModelId", GoogleModelEnvVar)
            ?? VKAIModelIds.Google.GeminiDecision1;
        var endpoint = _evalConfig.GetOptional("AI:MEAI:ProviderSettings:google:Endpoint", GoogleEndpointEnvVar);

        var datasetPath = Path.Combine(
            AppContext.BaseDirectory,
            "Cognition",
            "Intent",
            "Datasets",
            "default-turn-intent-eval-v1.json");
        var cases = IntentEvalDatasetLoader.LoadFromFile(datasetPath);
        cases.Should().NotBeEmpty();

        await using var sp = BuildEvalServiceProvider(
            new VKAIMEAIProviderSettings
            {
                Provider = VKAIProviderType.Google,
                ApiKey = new VKSensitiveString(apiKey),
                Endpoint = endpoint,
                DecisionModelId = modelId
            },
            modelId);

        var summary = await VKEvalRunner.RunAsync(
            "DefaultTurnIntent.Decisions.v1",
            cases,
            static c => c.Id,
            (evalCase, ct) => EvaluateCaseAsync(sp, modelId, evalCase, ct),
            maxConcurrency: 4);

        _output.WriteLine(summary.FormatReport());

        summary.TotalCount.Should().Be(cases.Count);
        summary.PassRate.Should().BeGreaterThanOrEqualTo(0.80, "overall triage pass rate must meet the 80% eval bar");
        summary.GetDimensionPassRate(nameof(VKDefaultTurnIntent.ShouldReply))
            .Should().BeGreaterThanOrEqualTo(0.85, "ShouldReply gate must meet 85% accuracy");
        summary.GetDimensionPassRate(nameof(VKDefaultTurnIntent.NeedsRecall))
            .Should().BeGreaterThanOrEqualTo(0.80, "NeedsRecall gate must meet 80% accuracy");
        summary.GetDimensionPassRate(nameof(VKDefaultTurnIntent.NeedsTool))
            .Should().BeGreaterThanOrEqualTo(0.80, "NeedsTool gate must meet 80% accuracy");
    }

    private static async ValueTask<VKEvalCaseResult> EvaluateCaseAsync(
        IServiceProvider rootServices,
        string modelId,
        IntentEvalCase evalCase,
        CancellationToken cancellationToken)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<IVKDecisionEngine>();

        var plan = VKDefaultTurnIntent.Plan;
        var request = BuildDecisionRequest(evalCase, plan, modelId);

        var startTimestamp = Stopwatch.GetTimestamp();
        var responseResult = await engine.EvaluateAsync(request, cancellationToken);
        var elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;

        if (!responseResult.IsSuccess || responseResult.Value is null)
        {
            return new VKEvalCaseResult
            {
                CaseId = evalCase.Id,
                Passed = false,
                LatencyMs = elapsedMs,
                FailureReason = $"Decision engine failed: {string.Join("; ", responseResult.Errors.Select(static e => e.ToString()))}"
            };
        }

        var confidences = new Dictionary<string, double>(StringComparer.Ordinal);
        var candidate = plan.ApplyDecisionAnswers(
            VKDefaultTurnIntent.Default,
            responseResult.Value.Answers,
            confidences);
        var finalIntent = plan.ApplyFieldConfidenceFallback(
            candidate,
            confidences,
            out var anyFallbackApplied);

        var shouldReplyMatch = finalIntent.ShouldReply == evalCase.ExpectedShouldReply;
        var needsRecallMatch = finalIntent.NeedsRecall == evalCase.ExpectedNeedsRecall;
        var needsToolMatch = finalIntent.NeedsTool == evalCase.ExpectedNeedsTool;
        var passed = shouldReplyMatch && needsRecallMatch && needsToolMatch;

        var dimensions = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            [nameof(VKDefaultTurnIntent.ShouldReply)] = shouldReplyMatch,
            [nameof(VKDefaultTurnIntent.NeedsRecall)] = needsRecallMatch,
            [nameof(VKDefaultTurnIntent.NeedsTool)] = needsToolMatch
        };

        var details = string.Create(
            CultureInfo.InvariantCulture,
            $"[{evalCase.Category}/{evalCase.Language}] fallback={anyFallbackApplied} " +
            $"conf=({GetConf(confidences, nameof(VKDefaultTurnIntent.ShouldReply)):F2}," +
            $"{GetConf(confidences, nameof(VKDefaultTurnIntent.NeedsRecall)):F2}," +
            $"{GetConf(confidences, nameof(VKDefaultTurnIntent.NeedsTool)):F2})");

        string? failureReason = null;
        if (!passed)
        {
            failureReason = string.Create(
                CultureInfo.InvariantCulture,
                $"Expected (Reply={evalCase.ExpectedShouldReply}, Recall={evalCase.ExpectedNeedsRecall}, Tool={evalCase.ExpectedNeedsTool}) " +
                $"but got (Reply={finalIntent.ShouldReply}, Recall={finalIntent.NeedsRecall}, Tool={finalIntent.NeedsTool})");
        }

        return new VKEvalCaseResult
        {
            CaseId = evalCase.Id,
            Passed = passed,
            LatencyMs = elapsedMs,
            FailureReason = failureReason,
            Dimensions = dimensions,
            Details = details
        };
    }

    private static VKDecisionRequest BuildDecisionRequest(
        IntentEvalCase evalCase,
        IVKIntentPlan<VKDefaultTurnIntent> plan,
        string modelId)
    {
        var questions = new List<VKDecisionQuestion>(plan.Questions.Count);
        foreach (var q in plan.Questions)
        {
            var type = q.Kind switch
            {
                VKIntentKind.YesNo => VKDecisionQuestionType.YesNo,
                VKIntentKind.Choice => VKDecisionQuestionType.Choice,
                VKIntentKind.Score => VKDecisionQuestionType.Score,
                _ => VKDecisionQuestionType.YesNo
            };

            var choices = q.Choices.Count == 0
                ? []
                : q.Choices.Select(static c => new VKDecisionChoiceOption
                {
                    Key = c.Name,
                    Description = c.Description
                }).ToList();

            questions.Add(new VKDecisionQuestion
            {
                Name = q.PropertyName,
                Type = type,
                Instructions = q.Instructions ?? q.PropertyName,
                Choices = choices
            });
        }

        var sb = new StringBuilder();
        if (evalCase.RecentTurns.Count > 0)
        {
            sb.AppendLine("[RECENT TURNS]");
            foreach (var turn in evalCase.RecentTurns)
            {
                sb.Append(turn.Role).Append(": ").AppendLine(turn.Content);
            }

            sb.AppendLine();
        }

        sb.AppendLine("[CURRENT INPUT]");
        sb.Append(evalCase.Input);

        return new VKDecisionRequest
        {
            Input = sb.ToString(),
            Questions = questions,
            ModelId = modelId
        };
    }

    private static double GetConf(Dictionary<string, double> confidences, string key) =>
        confidences.TryGetValue(key, out var value) ? value : 0.0;

    private ServiceProvider BuildEvalServiceProvider(
        VKAIMEAIProviderSettings settings,
        string decisionModelId)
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
            DefaultProvider = "eval",
            ProviderSettings = new Dictionary<string, VKAIMEAIProviderSettings>(StringComparer.OrdinalIgnoreCase)
            {
                ["eval"] = settings
            },
            TransportResilience = new VKAIMEAITransportResilienceOptions
            {
                MaxRetries = 1,
                AttemptTimeout = TimeSpan.FromSeconds(45),
                AllowNoOpResilience = true
            }
        })
        .AddGoogle();

        services.AddVKAIPsycheBlock(configuration);
        services.AddVKAICortexBlock(configuration)
            .AddVKIntent<VKDefaultTurnIntent>(o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = decisionModelId,
                ExtractionTimeoutMs = 45_000
            });

        return services.BuildServiceProvider();
    }
}
