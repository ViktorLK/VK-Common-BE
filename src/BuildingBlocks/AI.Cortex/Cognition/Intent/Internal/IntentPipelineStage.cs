using System;
using System.Collections.Generic;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Cognition.Intent.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Intent.Internal;

/// <summary>
/// Generic Psyche pipeline stage evaluating declarative <see cref="IVKIntentContract{TSelf}"/> contracts,
/// applying infrastructure roles (<c>QueryCue</c>, <c>RoutingProfile</c>, <c>ReplyGate</c>), and invoking
/// optional host <see cref="IVKIntentTurnApplier{TIntent}"/> handlers ([ADR-027], [CTX-10]).
/// </summary>
/// <typeparam name="TIntent">The declarative intent contract type.</typeparam>
[VKTrace("cortex.stage.intent")]
internal sealed class IntentPipelineStage<TIntent> : IVKPsychePipelineStage
    where TIntent : class, IVKIntentContract<TIntent>
{
    private readonly VKCognitionOptions _cognitionOptions;
    private readonly VKIntentOptions _options;
    private readonly IVKIntentRouter _intentRouter;
    private readonly ILogger<IntentPipelineStage<TIntent>> _logger;
    private readonly IEnumerable<IVKIntentTurnApplier<TIntent>> _appliers;

    public IntentPipelineStage(
        VKCognitionOptions cognitionOptions,
        VKIntentOptions options,
        IVKIntentRouter intentRouter,
        ILogger<IntentPipelineStage<TIntent>> logger,
        IEnumerable<IVKIntentTurnApplier<TIntent>>? appliers = null)
    {
        _cognitionOptions = VKGuard.NotNull(cognitionOptions);
        _options = VKGuard.NotNull(options);
        _intentRouter = VKGuard.NotNull(intentRouter);
        _logger = VKGuard.NotNull(logger);
        _appliers = appliers ?? [];
    }

    /// <inheritdoc />
    public VKPipelineSchedule Schedule => VKCortexPipelineScheduler.Before.Intent;

    /// <inheritdoc />
    public bool IsActive => _cognitionOptions.Enabled && _options.Enabled;

    /// <inheritdoc />
    public string TraceName => "cortex.stage.intent";

    /// <inheritdoc />
    public string StageName => "Intent";

    /// <inheritdoc />
    public async Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken)
    {
        VKGuard.NotNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var effectiveOptions = context.Args<VKIntentArgs>().Merge(_options);
        if (!_cognitionOptions.Enabled || !effectiveOptions.Enabled)
        {
            return VKResult.Success();
        }

        var sessionId = context.Request.SessionId.ToString();

        // Pre-resolved anti-reentrancy: reuse host-provided VKIntentResult<TIntent> or TIntent without double billing.
        var preResolvedResult = context.State<VKIntentResult<TIntent>>() ?? context.Args<VKIntentResult<TIntent>>();
        if (preResolvedResult is not null)
        {
            context.SetState(preResolvedResult);
            context.SetState(preResolvedResult.Value);
            _logger.IntentStageSkippedPreResolved(sessionId);
            return await ApplyAndFinishAsync(context, preResolvedResult, effectiveOptions, cancellationToken).ConfigureAwait(false);
        }

        var preResolvedValue = context.State<TIntent>() ?? context.Args<TIntent>();
        if (preResolvedValue is not null)
        {
            var wrapped = new VKIntentResult<TIntent>
            {
                Value = preResolvedValue,
                Source = "PreResolved",
                UsedFallback = false,
                ElapsedMs = 0.0
            };
            context.SetState(wrapped);
            context.SetState(preResolvedValue);
            _logger.IntentStageSkippedPreResolved(sessionId);
            return await ApplyAndFinishAsync(context, wrapped, effectiveOptions, cancellationToken).ConfigureAwait(false);
        }

        if (context.IsWeaveOnly || context.IsSandbox)
        {
            _logger.IntentStageSkippedMode(sessionId);
            return VKResult.Success();
        }

        var input = context.EffectiveUserInput;
        if (string.IsNullOrWhiteSpace(input))
        {
            return VKResult.Success();
        }

        var intentArgs = BuildIntentArgs(context, effectiveOptions);
        var evalResult = await _intentRouter
            .EvaluateAsync<TIntent>(input, intentArgs, cancellationToken)
            .ConfigureAwait(false);

        if (evalResult.IsFailure)
        {
            return VKResult.Failure(evalResult.Errors);
        }

        var intentResult = evalResult.Value;
        context.SetState(intentResult);
        context.SetState(intentResult.Value);

        return await ApplyAndFinishAsync(context, intentResult, effectiveOptions, cancellationToken).ConfigureAwait(false);
    }

    private async Task<VKResult> ApplyAndFinishAsync(
        VKPsycheContext context,
        VKIntentResult<TIntent> intentResult,
        VKIntentOptions options,
        CancellationToken cancellationToken)
    {
        var plan = TIntent.Plan;
        var value = intentResult.Value;

        var routingProfile = plan.GetRoutingProfile(value);
        if (!string.IsNullOrWhiteSpace(routingProfile))
        {
            var existingChatArgs = context.Args<VKChatArgs>() ?? new VKChatArgs();
            if (string.IsNullOrWhiteSpace(existingChatArgs.RoutingProfile))
            {
                context.SetArgs(existingChatArgs with { RoutingProfile = routingProfile });
            }
        }

        if (options.EnablePromptInjection)
        {
            var xml = FormatInfrastructurePrompt(plan, value);
            if (!string.IsNullOrEmpty(xml))
            {
                context.AddSegment(new VKPromptSegment
                {
                    Coordinates = new VKPromptCoordinates
                    {
                        TagName = "intent_context",
                        RelativeDepth = options.RelativeDepth,
                        DepthPriority = options.DepthPriority,
                        Role = VKChatRole.System
                    },
                    Payload = new VKPromptPayload
                    {
                        Content = xml
                    }
                });
            }
        }

        if (options.RespectShouldRespondGating && plan.GetReplyGate(value) == false && !context.IsWeaveOnly)
        {
            context.Complete();
        }

        foreach (var applier in _appliers)
        {
            var applierResult = await applier.ApplyAsync(context, intentResult, cancellationToken).ConfigureAwait(false);
            if (applierResult.IsFailure)
            {
                return applierResult;
            }
        }

        return VKResult.Success();
    }

    private static VKIntentArgs BuildIntentArgs(VKPsycheContext context, VKIntentOptions options)
    {
        var baseArgs = context.Args<VKIntentArgs>() ?? new VKIntentArgs();

        IReadOnlyList<VKChatMessage>? recentHistory = baseArgs.RecentHistory;
        var turnCap = Math.Max(options.SharedInputTurns, options.MaxHistoryMessages);
        if (recentHistory is null && context.Echoes.Count > 0 && turnCap > 0)
        {
            var start = Math.Max(0, context.Echoes.Count - turnCap);
            var list = new List<VKChatMessage>(context.Echoes.Count - start);
            for (var i = start; i < context.Echoes.Count; i++)
            {
                var echo = context.Echoes[i];
                if (!string.IsNullOrWhiteSpace(echo.Content))
                {
                    list.Add(VKChatMessage.FromText(echo.Role, echo.Content));
                }
            }
            recentHistory = list;
        }

        var chatArgs = baseArgs.ChatArgs ?? context.Args<VKChatArgs>();

        return baseArgs with
        {
            RecentHistory = recentHistory,
            ChatArgs = chatArgs
        };
    }

    private static string? FormatInfrastructurePrompt(IVKIntentPlan<TIntent> plan, TIntent value)
    {
        var queryCue = plan.GetQueryCue(value);
        var recallGate = plan.GetRecallGate(value);
        var toolGate = plan.GetToolGate(value);

        if (string.IsNullOrWhiteSpace(queryCue) && recallGate is null && toolGate is null)
        {
            return null;
        }

        var sb = new StringBuilder(160);
        sb.AppendLine("<intent_context>");
        if (recallGate.HasValue || toolGate.HasValue)
        {
            sb.Append("  <gates");
            if (recallGate.HasValue)
            {
                sb.Append(" needs_recall=\"").Append(recallGate.Value ? "true" : "false").Append('\"');
            }
            if (toolGate.HasValue)
            {
                sb.Append(" needs_tool=\"").Append(toolGate.Value ? "true" : "false").Append('\"');
            }
            sb.AppendLine(" />");
        }

        if (!string.IsNullOrWhiteSpace(queryCue))
        {
            sb.Append("  <query_cue>").Append(SecurityElement.Escape(queryCue)).AppendLine("</query_cue>");
        }

        sb.Append("</intent_context>");
        return sb.ToString();
    }
}
