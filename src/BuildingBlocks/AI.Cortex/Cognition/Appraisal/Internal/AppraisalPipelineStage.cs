using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Cognition.Appraisal.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Appraisal.Internal;

/// <summary>
/// Psyche pipeline stage executing stateless single-turn pragmatic appraisal concurrently with Attention.
/// Skips re-execution when pre-resolved and skips side effects in WeaveOnly/Sandbox modes ([CTX-08], [CTX-10]).
/// </summary>
[VKTrace("cortex.stage.appraisal")]
internal sealed class AppraisalPipelineStage : IVKPsychePipelineStage
{
    private readonly VKCognitionOptions _cognitionOptions;
    private readonly VKAppraisalOptions _options;
    private readonly IVKAppraisalEngine _appraisalEngine;
    private readonly ILogger<AppraisalPipelineStage> _logger;

    public AppraisalPipelineStage(
        VKCognitionOptions cognitionOptions,
        VKAppraisalOptions options,
        IVKAppraisalEngine appraisalEngine,
        ILogger<AppraisalPipelineStage> logger)
    {
        _cognitionOptions = VKGuard.NotNull(cognitionOptions);
        _options = VKGuard.NotNull(options);
        _appraisalEngine = VKGuard.NotNull(appraisalEngine);
        _logger = VKGuard.NotNull(logger);
    }

    /// <inheritdoc />
    public VKPipelineSchedule Schedule => VKCortexPipelineScheduler.Before.Appraisal;

    /// <inheritdoc />
    public bool IsActive => _cognitionOptions.Enabled && _options.Enabled;

    /// <inheritdoc />
    public string TraceName => "cortex.stage.appraisal";

    /// <inheritdoc />
    public string StageName => "Appraisal";

    /// <inheritdoc />
    public async Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken)
    {
        VKGuard.NotNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var effectiveOptions = context.Args<VKAppraisalArgs>().Merge(_options);
        if (!_cognitionOptions.Enabled || !effectiveOptions.Enabled)
        {
            return VKResult.Success();
        }

        var sessionId = context.Request.SessionId.ToString();

        var preResolved = context.State<VKAppraisal>() ?? context.Args<VKAppraisal>();
        if (preResolved is not null)
        {
            context.SetState(preResolved);
            _logger.AppraisalStageSkipped(sessionId, "PreResolved");
            InjectAppraisalSegment(context, preResolved, effectiveOptions);
            return VKResult.Success();
        }

        if (context.IsWeaveOnly || context.IsSandbox)
        {
            _logger.AppraisalStageSkipped(sessionId, "WeaveOnlyOrSandbox");
            return VKResult.Success();
        }

        var input = context.EffectiveUserInput;
        if (string.IsNullOrWhiteSpace(input))
        {
            return VKResult.Success();
        }

        var intent = context.State<VKIntentContext>();
        var appraisalArgs = BuildAppraisalArgs(context, effectiveOptions);

        var result = await _appraisalEngine
            .AppraiseAsync(input, intent, appraisalArgs, cancellationToken)
            .ConfigureAwait(false);

        if (result.IsSuccess)
        {
            context.SetState(result.Value);
            InjectAppraisalSegment(context, result.Value, effectiveOptions);
        }

        return VKResult.Success();
    }

    private static VKAppraisalArgs BuildAppraisalArgs(VKPsycheContext context, VKAppraisalOptions options)
    {
        var baseArgs = context.Args<VKAppraisalArgs>() ?? new VKAppraisalArgs();

        IReadOnlyList<VKChatMessage>? recentHistory = baseArgs.RecentHistory;
        if (recentHistory is null && context.Echoes.Count > 0 && options.MaxHistoryMessages > 0)
        {
            var start = Math.Max(0, context.Echoes.Count - options.MaxHistoryMessages);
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

    private static void InjectAppraisalSegment(
        VKPsycheContext context,
        VKAppraisal appraisal,
        VKAppraisalOptions options)
    {
        if (!options.EnablePromptInjection)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(appraisal.Summary)
            && string.IsNullOrWhiteSpace(appraisal.UnstatedIntent)
            && string.IsNullOrWhiteSpace(appraisal.PragmaticTone)
            && appraisal.AnticipatedOutcomes.Count == 0
            && appraisal.PotentialRisks.Count == 0)
        {
            return;
        }

        var content = AppraisalPromptFormatter.Format(appraisal);
        context.AddSegment(new VKPromptSegment
        {
            Coordinates = new VKPromptCoordinates
            {
                TagName = "pragmatic_appraisal",
                RelativeDepth = options.RelativeDepth,
                DepthPriority = options.DepthPriority,
                Role = VKChatRole.System
            },
            Payload = new VKPromptPayload
            {
                Content = content
            }
        });
    }
}
