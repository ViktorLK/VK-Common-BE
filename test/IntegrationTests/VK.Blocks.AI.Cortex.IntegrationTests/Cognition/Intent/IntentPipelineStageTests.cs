using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI.Cortex.IntegrationTests.Cognition.Intent.Fixtures;
using VK.Blocks.AI.Psyche;

namespace VK.Blocks.AI.Cortex.IntegrationTests.Cognition.Intent;

[Trait("Category", "Integration")]
public sealed class IntentPipelineStageTests
{
    [Fact]
    public async Task ExecuteAsync_WhenNeedsRecallTrue_RunsStage2EidosAndInjectsIntentContextXml()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = VKAIModelIds.Google.GeminiDecision1,
                GenerationModelId = VKAIModelIds.Google.Gemini38Flash,
                EnablePromptInjection = true
            });

        host.HttpHandler
            .OnPathContains(
                "/v1beta/decisions",
                _ => VKRecordingHttpMessageHandler.JsonResponse(
                    IntentWirePayloads.GoogleDecisionsResponse(
                        shouldReply: true,
                        needsRecall: true,
                        needsRecallProb: 0.93,
                        needsTool: false,
                        needsToolProb: 0.95)))
            .OnPathContains(
                ":generateContent",
                _ => VKRecordingHttpMessageHandler.JsonResponse(
                    IntentWirePayloads.GoogleGenerateContentJson(
                        IntentWirePayloads.DefaultTurnIntentEnvelopeJson(
                            shouldReply: true,
                            needsRecall: true,
                            needsTool: false,
                            queryCue: "Q4 release & rollout checklist"))));

        await using var scope = host.CreateAsyncScope();
        var stage = IntentPipelineTestHost<VKDefaultTurnIntent>.ResolveIntentStage(scope.ServiceProvider);
        var context = host.CreatePsycheContext(scope.ServiceProvider, "What was in our Q4 checklist?");

        var result = await stage.ExecuteAsync(context, CancellationToken.None);

        result.Should().BeSuccess();
        context.IsCompleted.Should().BeFalse();

        var intentSegment = context.Segments.Single(static s => s.Coordinates.TagName == "intent_context");
        intentSegment.Payload.Content.Should().Contain("<intent_context>");
        intentSegment.Payload.Content.Should().Contain("needs_recall=\"true\"");
        intentSegment.Payload.Content.Should().Contain("needs_tool=\"false\"");
        intentSegment.Payload.Content.Should().Contain("<query_cue>Q4 release &amp; rollout checklist</query_cue>");
    }

    [Fact]
    public async Task ExecuteAsync_WhenReplyGateFalseAndRespectGatingEnabled_SkipsStage2AndCompletesContext()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                RespectShouldRespondGating = true
            });

        // Even though NeedsRecall is true, ReplyGate == false MUST skip Stage 2 and complete the context.
        host.HttpHandler.OnPathContains(
            "/v1beta/decisions",
            _ => VKRecordingHttpMessageHandler.JsonResponse(
                IntentWirePayloads.GoogleDecisionsResponse(
                    shouldReply: false,
                    shouldReplyProb: 0.97,
                    needsRecall: true,
                    needsRecallProb: 0.90)));

        await using var scope = host.CreateAsyncScope();
        var stage = IntentPipelineTestHost<VKDefaultTurnIntent>.ResolveIntentStage(scope.ServiceProvider);
        var context = host.CreatePsycheContext(scope.ServiceProvider, "ok");

        var result = await stage.ExecuteAsync(context, CancellationToken.None);

        result.Should().BeSuccess();
        context.IsCompleted.Should().BeTrue();
        host.HttpHandler.Requests.Should().HaveCount(1);
    }

    [Fact]
    public async Task ExecuteAsync_WhenReplyGateFalseAndRespectGatingDisabled_SkipsStage2WithoutCompletingContext()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                RespectShouldRespondGating = false
            });

        host.HttpHandler.OnPathContains(
            "/v1beta/decisions",
            _ => VKRecordingHttpMessageHandler.JsonResponse(
                IntentWirePayloads.GoogleDecisionsResponse(
                    shouldReply: false,
                    shouldReplyProb: 0.95,
                    needsRecall: true,
                    needsRecallProb: 0.90)));

        await using var scope = host.CreateAsyncScope();
        var stage = IntentPipelineTestHost<VKDefaultTurnIntent>.ResolveIntentStage(scope.ServiceProvider);
        var context = host.CreatePsycheContext(scope.ServiceProvider, "ok");

        var result = await stage.ExecuteAsync(context, CancellationToken.None);

        result.Should().BeSuccess();
        context.IsCompleted.Should().BeFalse();
        host.HttpHandler.Requests.Should().HaveCount(1);
    }

    [Fact]
    public async Task ExecuteAsync_WithCustomContract_AppliesDecisionAnswersAndInvokesHostTurnApplier()
    {
        await using var host = IntentPipelineTestHost<SampleDomainIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = VKAIModelIds.Google.GeminiDecision1,
                GenerationModelId = VKAIModelIds.Google.Gemini38Flash
            });

        var answers = new JsonObject
        {
            ["ShouldReply"] = new JsonObject { ["noul"] = 0.94 },
            ["NeedsRecall"] = new JsonObject { ["noul"] = 0.91 },
            ["Topic"] = new JsonObject
            {
                ["choice"] = nameof(SampleDomainTopic.TechnicalSupport),
                ["probabilities"] = new JsonObject
                {
                    [nameof(SampleDomainTopic.General)] = 0.04,
                    [nameof(SampleDomainTopic.Billing)] = 0.07,
                    [nameof(SampleDomainTopic.TechnicalSupport)] = 0.89
                }
            },
            ["Urgency"] = new JsonObject
            {
                ["score"] = 1.9,
                ["probabilities"] = new JsonArray(0.02, 0.08, 0.90),
                ["confidence"] = 0.90
            }
        };

        host.HttpHandler
            .OnPathContains(
                "/v1beta/decisions",
                _ => VKRecordingHttpMessageHandler.JsonResponse(IntentWirePayloads.GoogleDecisionsRaw(answers)))
            .OnPathContains(
                ":generateContent",
                _ => VKRecordingHttpMessageHandler.JsonResponse(
                    IntentWirePayloads.GoogleGenerateContentJson(
                        IntentWirePayloads.SampleDomainIntentEnvelopeJson(
                            shouldReply: true,
                            needsRecall: true,
                            topic: SampleDomainTopic.TechnicalSupport,
                            urgency: SampleUrgencyLevel.High,
                            routingProfile: "deep-support",
                            queryCue: "production outage 503 trace"))));

        await using var scope = host.CreateAsyncScope();

        // AddVKIntent<SampleDomainIntent> must replace the default VKDefaultTurnIntent stage.
        var intentStages = scope.ServiceProvider.GetServices<IVKPsychePipelineStage>()
            .Where(static s => string.Equals(s.StageName, "Intent", StringComparison.Ordinal))
            .ToList();
        intentStages.Should().HaveCount(1);

        var context = host.CreatePsycheContext(scope.ServiceProvider, "Production API is returning 503!");
        var result = await intentStages[0].ExecuteAsync(context, CancellationToken.None);

        result.Should().BeSuccess();

        var resolvedIntent = context.State<SampleDomainIntent>();
        resolvedIntent.Should().NotBeNull();
        resolvedIntent!.ShouldReply.Should().BeTrue();
        resolvedIntent.NeedsRecall.Should().BeTrue();
        resolvedIntent.Topic.Should().Be(SampleDomainTopic.TechnicalSupport);
        resolvedIntent.Urgency.Should().Be(SampleUrgencyLevel.High);
        resolvedIntent.RoutingProfile.Should().Be("deep-support");
        resolvedIntent.QueryCue.Should().Be("production outage 503 trace");

        context.Args<VKChatArgs>()?.RoutingProfile.Should().Be("deep-support");
        context.State<AppliedIntentMarker>().Should().Be(new AppliedIntentMarker(nameof(SampleDomainIntent), "Decisions"));
        host.Applier.AppliedResults.Should().HaveCount(1);
    }

    [Fact]
    public async Task ExecuteAsync_WhenPreResolvedOrWeaveOnlyOrSandbox_SkipsAllExternalHttpCalls()
    {
        await using var host = IntentPipelineTestHost<SampleDomainIntent>.Create(
            intentTransform: o => o with { Strategy = VKIntentStrategy.Decisions });

        await using var scope = host.CreateAsyncScope();
        var stage = IntentPipelineTestHost<SampleDomainIntent>.ResolveIntentStage(scope.ServiceProvider);

        // 1. Pre-resolved VKIntentResult<TIntent> still injects prompt & invokes applier without HTTP.
        var preResolvedCtx = host.CreatePsycheContext(scope.ServiceProvider, "Pre-resolved turn");
        preResolvedCtx.SetState(new VKIntentResult<SampleDomainIntent>
        {
            Value = new SampleDomainIntent
            {
                ShouldReply = true,
                NeedsRecall = true,
                Topic = SampleDomainTopic.Billing,
                Urgency = SampleUrgencyLevel.Medium,
                RoutingProfile = "billing-fast",
                QueryCue = "invoice 2026-12"
            },
            Source = "Ingress.Rule",
            UsedFallback = false,
            ElapsedMs = 0.0
        });

        var preResult = await stage.ExecuteAsync(preResolvedCtx, CancellationToken.None);
        preResult.Should().BeSuccess();
        preResolvedCtx.State<AppliedIntentMarker>().Should().NotBeNull();
        preResolvedCtx.Args<VKChatArgs>()?.RoutingProfile.Should().Be("billing-fast");

        // 2. WeaveOnly skips intent evaluation.
        var weaveCtx = host.CreatePsycheContext(scope.ServiceProvider, "Weave only", weaveOnly: true);
        var weaveResult = await stage.ExecuteAsync(weaveCtx, CancellationToken.None);
        weaveResult.Should().BeSuccess();

        // 3. Sandbox skips intent evaluation.
        var sandboxCtx = host.CreatePsycheContext(scope.ServiceProvider, "Sandbox trial", sandbox: true);
        var sandboxResult = await stage.ExecuteAsync(sandboxCtx, CancellationToken.None);
        sandboxResult.Should().BeSuccess();

        host.HttpHandler.Requests.Should().BeEmpty();
    }
}
