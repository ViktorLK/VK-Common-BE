using System;
using System.Collections.Generic;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI.Cortex.IntegrationTests.Cognition.Intent.Fixtures;
using VK.Blocks.AI.Synapse;

namespace VK.Blocks.AI.Cortex.IntegrationTests.Cognition.Intent;

[Trait("Category", "Integration")]
public sealed class TwoSpeedDecisionsPipelineTests
{
    [Fact]
    public async Task EvaluateAsync_WhenDecisionsReturnsNeedsRecallFalse_SkipsStage2AndMakesSingleHttpCall()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = VKAIModelIds.Google.GeminiDecision1,
                GenerationModelId = VKAIModelIds.Google.Gemini38Flash
            });

        host.HttpHandler.OnPathContains(
            "/v1beta/decisions",
            _ => VKRecordingHttpMessageHandler.JsonResponse(
                IntentWirePayloads.GoogleDecisionsResponse(shouldReply: true, needsRecall: false, needsTool: false)));

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("Hello there!");

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("Decisions");
        value.UsedFallback.Should().BeFalse();
        value.Value.ShouldReply.Should().BeTrue();
        value.Value.NeedsRecall.Should().BeFalse();
        value.Value.NeedsTool.Should().BeFalse();
        value.Value.QueryCue.Should().BeNull();

        host.HttpHandler.Requests.Should().HaveCount(1);
        host.HttpHandler.Requests[0].RequestUri.AbsolutePath.Should().EndWith("/v1beta/decisions");
    }

    [Fact]
    public async Task EvaluateAsync_WhenDecisionAndGenerationModelsDiffer_SendsSeparateModelIdsOnWire()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = VKAIModelIds.Google.GeminiDecision1,
                GenerationModelId = VKAIModelIds.Google.Gemini38Flash
            });

        host.HttpHandler
            .OnPathContains(
                "/v1beta/decisions",
                _ => VKRecordingHttpMessageHandler.JsonResponse(
                    IntentWirePayloads.GoogleDecisionsResponse(shouldReply: true, needsRecall: true, needsRecallProb: 0.94)))
            .OnPathContains(
                ":generateContent",
                _ => VKRecordingHttpMessageHandler.JsonResponse(
                    IntentWirePayloads.GoogleGenerateContentJson(
                        IntentWirePayloads.DefaultTurnIntentEnvelopeJson(
                            shouldReply: true,
                            needsRecall: true,
                            queryCue: "deployment rollback steps"))));

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("How do I roll it back?");

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("Decisions");
        value.Value.NeedsRecall.Should().BeTrue();
        value.Value.QueryCue.Should().Be("deployment rollback steps");

        host.HttpHandler.Requests.Should().HaveCount(2);
        var decisionsReq = host.HttpHandler.Requests[0];
        var generationReq = host.HttpHandler.Requests[1];

        using var decisionDoc = JsonDocument.Parse(decisionsReq.Body!);
        decisionDoc.RootElement.GetProperty("model").GetString().Should().Be(VKAIModelIds.Google.GeminiDecision1);

        generationReq.RequestUri.OriginalString.Should().Contain(VKAIModelIds.Google.Gemini38Flash);
        generationReq.RequestUri.OriginalString.Should().NotContain(VKAIModelIds.Google.GeminiDecision1);
    }

    [Fact]
    public async Task EvaluateAsync_WhenOneFieldBelowMinConfidenceWithoutEscalateTo_FallsBackOnlyThatField()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = VKAIModelIds.Google.GeminiDecision1
            });

        // ShouldReply MinConfidence = 0.80 (0.95 passes), NeedsRecall MinConfidence = 0.70 (0.55 falls back to Default=false)
        host.HttpHandler.OnPathContains(
            "/v1beta/decisions",
            _ => VKRecordingHttpMessageHandler.JsonResponse(
                IntentWirePayloads.GoogleDecisionsResponse(
                    shouldReply: true,
                    shouldReplyProb: 0.95,
                    needsRecall: true,
                    needsRecallProb: 0.55,
                    needsTool: true,
                    needsToolProb: 0.91)));

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("Run a quick check");

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("Decisions");
        value.UsedFallback.Should().BeTrue();
        value.Value.ShouldReply.Should().BeTrue();
        value.Value.NeedsRecall.Should().BeFalse();
        value.Value.NeedsTool.Should().BeTrue();

        host.HttpHandler.Requests.Should().HaveCount(1);
    }

    [Fact]
    public async Task EvaluateAsync_WhenFieldBelowMinConfidenceWithEscalateToStructuredOutput_EscalatesToEidos()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                EscalateTo = VKIntentStrategy.StructuredOutput,
                DecisionModelId = VKAIModelIds.Google.GeminiDecision1,
                GenerationModelId = VKAIModelIds.Google.Gemini38Flash
            });

        host.HttpHandler
            .OnPathContains(
                "/v1beta/decisions",
                _ => VKRecordingHttpMessageHandler.JsonResponse(
                    IntentWirePayloads.GoogleDecisionsResponse(
                        shouldReply: true,
                        shouldReplyProb: 0.95,
                        needsRecall: true,
                        needsRecallProb: 0.52)))
            .OnPathContains(
                ":generateContent",
                _ => VKRecordingHttpMessageHandler.JsonResponse(
                    IntentWirePayloads.GoogleGenerateContentJson(
                        IntentWirePayloads.DefaultTurnIntentEnvelopeJson(
                            shouldReply: true,
                            needsRecall: false,
                            needsTool: false))));

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("Ambiguous message");

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("LLM.Escalated.StructuredSeam");
        value.Value.ShouldReply.Should().BeTrue();
        value.Value.NeedsRecall.Should().BeFalse();

        host.HttpHandler.Requests.Should().HaveCount(2);
        host.HttpHandler.Requests[0].RequestUri.AbsolutePath.Should().EndWith("/v1beta/decisions");
        host.HttpHandler.Requests[1].RequestUri.OriginalString.Should().Contain(VKAIModelIds.Google.Gemini38Flash);
    }

    [Fact]
    public async Task EvaluateAsync_WhenDecisionsUnsupportedWithEscalateToStructuredOutput_EscalatesToEidos()
    {
        var nonDecisionsConnections = new[]
        {
            new VKAIConnection
            {
                Id = "google-chat-only",
                Name = "Google Chat Only",
                Provider = VKAIProviderType.Google,
                ModelId = VKAIModelIds.Google.Gemini38Flash,
                Endpoint = "https://google.test",
                Enabled = true
            }
        };

        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                EscalateTo = VKIntentStrategy.StructuredOutput,
                GenerationModelId = VKAIModelIds.Google.Gemini38Flash
            },
            synapseConnections: nonDecisionsConnections);

        host.HttpHandler.OnPathContains(
            ":generateContent",
            _ => VKRecordingHttpMessageHandler.JsonResponse(
                IntentWirePayloads.GoogleGenerateContentJson(
                    IntentWirePayloads.DefaultTurnIntentEnvelopeJson(shouldReply: true, needsRecall: false))));

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("Hello");

        result.Should().BeSuccess();
        host.HttpHandler.Requests.Should().HaveCount(1);
        var value = result.Value!;
        value.Source.Should().Be("LLM.Escalated.StructuredSeam");
        host.HttpHandler.Requests[0].RequestUri.OriginalString.Should().Contain(":generateContent");
    }

    [Fact]
    public async Task EvaluateAsync_WhenSynapseHasNoDecisionsCandidateWithoutEscalateTo_ReturnsDecisionsNotSupportedFailure()
    {
        var nonDecisionsConnections = new[]
        {
            new VKAIConnection
            {
                Id = "google-chat-only",
                Name = "Google Chat Only",
                Provider = VKAIProviderType.Google,
                ModelId = VKAIModelIds.Google.Gemini38Flash,
                Endpoint = "https://google.test",
                Enabled = true
            }
        };

        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                EscalateTo = null
            },
            synapseConnections: nonDecisionsConnections);

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("Hello");

        result.Should().BeFailure(VKAIErrors.DecisionsNotSupported);
        host.HttpHandler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task EvaluateAsync_WhenProviderNotConfiguredWithoutEscalateTo_ReturnsDecisionsNotConfiguredFailure()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                EscalateTo = null
            },
            includeSynapse: false,
            configureGoogleProvider: false,
            configureOpenAIProvider: false);

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("Hello");

        result.Should().BeFailure(VKAIErrors.DecisionsNotConfigured);
        host.HttpHandler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task EvaluateAsync_WhenDecisionsEngineMissingWithoutEscalateTo_ReturnsDecisionsStrategyNotConfiguredFailure()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                EscalateTo = null
            },
            includeDecisionEngine: false);

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("Hello");

        result.Should().BeFailure(VKIntentErrors.DecisionsStrategyNotConfigured);
        host.HttpHandler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task EvaluateAsync_WhenDecisionsEndpointReturnsHttp500WithoutEscalateTo_FailsOpenWithFallbackSource()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                EscalateTo = null
            });

        host.HttpHandler.OnPathContains(
            "/v1beta/decisions",
            _ => VKRecordingHttpMessageHandler.JsonResponse("{\"error\":\"internal\"}", HttpStatusCode.InternalServerError));

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("Hello");

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("Fallback.DecisionsFailure");
        value.UsedFallback.Should().BeTrue();
        value.Value.Should().Be(VKDefaultTurnIntent.Default);
    }

    [Fact]
    public async Task EvaluateAsync_WhenDecisionsExceedsBudgetShareTimeout_FailsOpenWithSLATimeout()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                ExtractionTimeoutMs = 5_000,
                BudgetShare = 0.10
            });

        var requestEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.HttpHandler.OnPathContains(
            "/v1beta/decisions",
            async (_, ct) =>
            {
                requestEntered.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return VKRecordingHttpMessageHandler.JsonResponse(IntentWirePayloads.GoogleDecisionsResponse());
            });

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        // RemainingTurnDeadline = 1000ms * BudgetShare 0.10 => 100ms effective SLA timeout.
        var evalTask = router.EvaluateAsync<VKDefaultTurnIntent>(
            "Slow network call",
            new VKIntentArgs { RemainingTurnDeadline = TimeSpan.FromMilliseconds(1_000) });

        await requestEntered.Task;
        (await host.TimeProvider.WaitForActiveTimersAsync(1)).Should().BeTrue();

        host.TimeProvider.Advance(TimeSpan.FromMilliseconds(150));

        var result = await evalTask;

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("Fallback.SLATimeout");
        value.UsedFallback.Should().BeTrue();
        value.Value.Should().Be(VKDefaultTurnIntent.Default);
    }

    [Fact]
    public async Task EvaluateAsync_WhenRemainingTurnDeadlineIsZero_ShortCircuitsWithBudgetExhausted()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions
            });

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>(
            "Hello",
            new VKIntentArgs { RemainingTurnDeadline = TimeSpan.Zero });

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("Fallback.BudgetExhausted");
        value.UsedFallback.Should().BeTrue();
        value.Value.Should().Be(VKDefaultTurnIntent.Default);
        host.HttpHandler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task EvaluateAsync_WhenAllRolesPreResolved_ShortCircuitsWithIngressPreResolvedAndZeroHttpCalls()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions
            });

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>(
            "Hello",
            new VKIntentArgs
            {
                PreResolvedRoles = new Dictionary<VKIntentRole, object>
                {
                    [VKIntentRole.ReplyGate] = true,
                    [VKIntentRole.RecallGate] = false,
                    [VKIntentRole.ToolGate] = false
                }
            });

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("Ingress.PreResolved");
        value.UsedFallback.Should().BeFalse();
        value.Value.ShouldReply.Should().BeTrue();
        value.Value.NeedsRecall.Should().BeFalse();
        value.Value.NeedsTool.Should().BeFalse();
        host.HttpHandler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task EvaluateAsync_WhenPreResolvedRolesPartial_PreservesPreResolvedValueAndEvaluatesRemainingFields()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = VKAIModelIds.Google.GeminiDecision1
            });

        // Decisions returns ShouldReply=false, NeedsTool=true; PreResolved ReplyGate=true must win.
        host.HttpHandler.OnPathContains(
            "/v1beta/decisions",
            _ => VKRecordingHttpMessageHandler.JsonResponse(
                IntentWirePayloads.GoogleDecisionsResponse(
                    shouldReply: false,
                    shouldReplyProb: 0.95,
                    needsRecall: false,
                    needsRecallProb: 0.92,
                    needsTool: true,
                    needsToolProb: 0.93)));

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>(
            "Check order 123",
            new VKIntentArgs
            {
                PreResolvedRoles = new Dictionary<VKIntentRole, object>
                {
                    [VKIntentRole.ReplyGate] = true
                }
            });

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("Decisions");
        value.Value.ShouldReply.Should().BeTrue();
        value.Value.NeedsRecall.Should().BeFalse();
        value.Value.NeedsTool.Should().BeTrue();
        host.HttpHandler.Requests.Should().HaveCount(1);
    }

    [Fact]
    public async Task EvaluateAsync_WhenHistoryExceedsMaxInputTokens_KeepsMostRecentTurnsAndDropsOldestAndSystemMessages()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                SharedInputTurns = 6,
                MaxInputTokens = 30
            });

        host.HttpHandler.OnPathContains(
            "/v1beta/decisions",
            _ => VKRecordingHttpMessageHandler.JsonResponse(
                IntentWirePayloads.GoogleDecisionsResponse(shouldReply: true, needsRecall: false)));

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>(
            "Current question",
            new VKIntentArgs
            {
                RecentHistory =
                [
                    VKChatMessage.FromText(VKChatRole.System, "SYSTEM_SECRET_MARKER"),
                    VKChatMessage.FromText(VKChatRole.User, "OLD_TURN_MARKER_ALPHA padding words to exceed token budget easily"),
                    VKChatMessage.FromText(VKChatRole.Assistant, "OLD_TURN_MARKER_BETA more padding words to exceed token budget"),
                    VKChatMessage.FromText(VKChatRole.User, "NEW_TURN_MARKER_OMEGA")
                ]
            });

        result.Should().BeSuccess();
        host.HttpHandler.Requests.Should().HaveCount(1);

        using var doc = JsonDocument.Parse(host.HttpHandler.Requests[0].Body!);
        var wireInput = doc.RootElement.GetProperty("input").GetString()!;
        wireInput.Should().Contain("NEW_TURN_MARKER_OMEGA");
        wireInput.Should().NotContain("OLD_TURN_MARKER_ALPHA");
        wireInput.Should().NotContain("SYSTEM_SECRET_MARKER");
    }

    [Fact]
    public async Task EvaluateAsync_WhenStage1SucceedsAndStage2FailsWithHttp500_PreservesStage1DecisionsWithUsedFallbackTrue()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = VKAIModelIds.Google.GeminiDecision1,
                GenerationModelId = VKAIModelIds.Google.Gemini38Flash
            });

        host.HttpHandler
            .OnPathContains(
                "/v1beta/decisions",
                _ => VKRecordingHttpMessageHandler.JsonResponse(
                    IntentWirePayloads.GoogleDecisionsResponse(
                        shouldReply: true,
                        shouldReplyProb: 0.96,
                        needsRecall: true,
                        needsRecallProb: 0.94,
                        needsTool: true,
                        needsToolProb: 0.92)))
            .OnPathContains(
                ":generateContent",
                _ => VKRecordingHttpMessageHandler.JsonResponse("{\"error\":\"upstream\"}", HttpStatusCode.InternalServerError));

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("What did we decide earlier?");

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("Decisions");
        value.UsedFallback.Should().BeTrue();
        value.Value.ShouldReply.Should().BeTrue();
        value.Value.NeedsRecall.Should().BeTrue();
        value.Value.NeedsTool.Should().BeTrue();
        value.Value.QueryCue.Should().BeNull();
        host.HttpHandler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task EvaluateAsync_WhenStage1SucceedsAndStage2ExceedsSlaTimeout_FailsOpenWithSLATimeout()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = VKAIModelIds.Google.GeminiDecision1,
                GenerationModelId = VKAIModelIds.Google.Gemini38Flash,
                ExtractionTimeoutMs = 5_000,
                BudgetShare = 0.10
            });

        var stage2Entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.HttpHandler
            .OnPathContains(
                "/v1beta/decisions",
                _ => VKRecordingHttpMessageHandler.JsonResponse(
                    IntentWirePayloads.GoogleDecisionsResponse(shouldReply: true, needsRecall: true, needsRecallProb: 0.94)))
            .OnPathContains(
                ":generateContent",
                async (_, ct) =>
                {
                    stage2Entered.TrySetResult();
                    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                    return VKRecordingHttpMessageHandler.JsonResponse("{}");
                });

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        // RemainingTurnDeadline = 1000ms * BudgetShare 0.10 => 100ms effective SLA timeout.
        var evalTask = router.EvaluateAsync<VKDefaultTurnIntent>(
            "Slow stage 2 call",
            new VKIntentArgs { RemainingTurnDeadline = TimeSpan.FromMilliseconds(1_000) });

        await stage2Entered.Task;
        (await host.TimeProvider.WaitForActiveTimersAsync(1)).Should().BeTrue();

        host.TimeProvider.Advance(TimeSpan.FromMilliseconds(150));

        var result = await evalTask;

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("Fallback.SLATimeout");
        value.UsedFallback.Should().BeTrue();
        value.Value.Should().Be(VKDefaultTurnIntent.Default);
    }

    [Fact]
    public async Task EvaluateAsync_WhenCallerCancelsTokenMidFlight_PropagatesOperationCanceledException()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                ExtractionTimeoutMs = 30_000
            });

        var requestEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.HttpHandler.OnPathContains(
            "/v1beta/decisions",
            async (_, ct) =>
            {
                requestEntered.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return VKRecordingHttpMessageHandler.JsonResponse(IntentWirePayloads.GoogleDecisionsResponse());
            });

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();
        using var callerCts = new CancellationTokenSource();

        var evalTask = router.EvaluateAsync<VKDefaultTurnIntent>(
            "Canceled by caller",
            cancellationToken: callerCts.Token);

        await requestEntered.Task;
        callerCts.Cancel();

        Func<Task> act = async () => await evalTask;
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task EvaluateAsync_WithOpenAIProvider_WhenDecisionAndGenerationModelsDiffer_SendsSeparateModelIdsOnWire()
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
            },
            new VKAIConnection
            {
                Id = "openai-chat",
                Name = "OpenAI Chat",
                Provider = VKAIProviderType.OpenAI,
                ModelId = VKAIModelIds.OpenAI.Gpt6Sol,
                Endpoint = "https://openai.test/v1",
                Enabled = true
            }
        };

        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                DecisionModelId = VKAIModelIds.OpenAI.Gpt6Luna,
                GenerationModelId = VKAIModelIds.OpenAI.Gpt6Sol
            },
            synapseConnections: openAIConnections,
            defaultProvider: "openai");

        var openAIAnswers = new JsonArray
        {
            new JsonObject { ["name"] = "ShouldReply", ["probability"] = 0.96 },
            new JsonObject { ["name"] = "NeedsRecall", ["probability"] = 0.93 },
            new JsonObject { ["name"] = "NeedsTool", ["probability"] = 0.05 }
        };

        host.HttpHandler
            .OnPathContains(
                "/v1/decisions",
                _ => VKRecordingHttpMessageHandler.JsonResponse(IntentWirePayloads.OpenAIDecisionsRaw(openAIAnswers)))
            .OnPathContains(
                "/v1/chat/completions",
                _ => VKRecordingHttpMessageHandler.JsonResponse(
                    IntentWirePayloads.OpenAIChatCompletionJson(
                        IntentWirePayloads.DefaultTurnIntentEnvelopeJson(
                            shouldReply: true,
                            needsRecall: true,
                            queryCue: "openai rollback runbook"),
                        model: VKAIModelIds.OpenAI.Gpt6Sol)));

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var result = await router.EvaluateAsync<VKDefaultTurnIntent>("How did we fix the OpenAI timeout last week?");

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("Decisions");
        value.Value.NeedsRecall.Should().BeTrue();
        value.Value.QueryCue.Should().Be("openai rollback runbook");

        host.HttpHandler.Requests.Should().HaveCount(2);
        var decisionsReq = host.HttpHandler.Requests[0];
        var generationReq = host.HttpHandler.Requests[1];

        decisionsReq.RequestUri.AbsolutePath.Should().Be("/v1/decisions");
        using var decisionDoc = JsonDocument.Parse(decisionsReq.Body!);
        decisionDoc.RootElement.GetProperty("model").GetString().Should().Be(VKAIModelIds.OpenAI.Gpt6Luna);

        generationReq.RequestUri.AbsolutePath.Should().Be("/v1/chat/completions");
        using var genDoc = JsonDocument.Parse(generationReq.Body!);
        genDoc.RootElement.GetProperty("model").GetString().Should().Be(VKAIModelIds.OpenAI.Gpt6Sol);
    }

    [Fact]
    public async Task EvaluateAsync_WhenDecisionsExceedsExtractionTimeoutMsWithoutTurnDeadline_FailsOpenWithSLATimeout()
    {
        await using var host = IntentPipelineTestHost<VKDefaultTurnIntent>.Create(
            intentTransform: o => o with
            {
                Strategy = VKIntentStrategy.Decisions,
                ExtractionTimeoutMs = 250
            });

        var requestEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.HttpHandler.OnPathContains(
            "/v1beta/decisions",
            async (_, ct) =>
            {
                requestEntered.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return VKRecordingHttpMessageHandler.JsonResponse(IntentWirePayloads.GoogleDecisionsResponse());
            });

        await using var scope = host.CreateAsyncScope();
        var router = scope.ServiceProvider.GetRequiredService<IVKIntentRouter>();

        var evalTask = router.EvaluateAsync<VKDefaultTurnIntent>("Slow decisions call without turn deadline");

        await requestEntered.Task;
        (await host.TimeProvider.WaitForActiveTimersAsync(1)).Should().BeTrue();

        host.TimeProvider.Advance(TimeSpan.FromMilliseconds(300));

        var result = await evalTask;

        result.Should().BeSuccess();
        var value = result.Value!;
        value.Source.Should().Be("Fallback.SLATimeout");
        value.UsedFallback.Should().BeTrue();
        value.Value.Should().Be(VKDefaultTurnIntent.Default);
    }
}
