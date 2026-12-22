using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Cognition.Attention.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Attention.Internal;

/// <summary>
/// Psyche pipeline stage aggregating multi-source contextual candidates (Directives, Knowledge, Echoes,
/// and caller-supplied candidates) and applying <see cref="IVKAttentionFilter"/> while protecting mandatory
/// instructions ([CTX-10]).
/// </summary>
[VKTrace("cortex.stage.attention")]
internal sealed class AttentionPipelineStage : IVKPsychePipelineStage
{
    private readonly VKCognitionOptions _cognitionOptions;
    private readonly VKAttentionOptions _options;
    private readonly IVKAttentionFilter _attentionFilter;
    private readonly ILogger<AttentionPipelineStage> _logger;

    public AttentionPipelineStage(
        VKCognitionOptions cognitionOptions,
        VKAttentionOptions options,
        IVKAttentionFilter attentionFilter,
        ILogger<AttentionPipelineStage> logger)
    {
        _cognitionOptions = VKGuard.NotNull(cognitionOptions);
        _options = VKGuard.NotNull(options);
        _attentionFilter = VKGuard.NotNull(attentionFilter);
        _logger = VKGuard.NotNull(logger);
    }

    /// <inheritdoc />
    public VKPipelineSchedule Schedule => VKCortexPipelineScheduler.Before.Attention;

    /// <inheritdoc />
    public bool IsActive => _cognitionOptions.Enabled && _options.Enabled;

    /// <inheritdoc />
    public string TraceName => "cortex.stage.attention";

    /// <inheritdoc />
    public string StageName => "Attention";

    /// <inheritdoc />
    public async Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken)
    {
        VKGuard.NotNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var attentionArgs = context.Args<VKAttentionArgs>();
        var effectiveOptions = attentionArgs.Merge(_options);
        if (!_cognitionOptions.Enabled || !effectiveOptions.Enabled)
        {
            return VKResult.Success();
        }

        var sessionId = context.Request.SessionId.ToString();

        var preResolved = context.State<VKAttentionFocus>() ?? context.Args<VKAttentionFocus>();
        if (preResolved is not null)
        {
            context.SetState(preResolved);
            _logger.AttentionStageSkipped(sessionId, "PreResolved");
            InjectFocusSegment(context, preResolved, effectiveOptions);
            return VKResult.Success();
        }

        if (context.IsWeaveOnly || context.IsSandbox)
        {
            _logger.AttentionStageSkipped(sessionId, "WeaveOnlyOrSandbox");
            return VKResult.Success();
        }

        var candidates = CollectCandidates(context, attentionArgs, effectiveOptions);
        if (candidates.Count == 0)
        {
            return VKResult.Success();
        }

        var input = context.EffectiveUserInput ?? string.Empty;
        var focusResult = await _attentionFilter
            .FocusAsync(input, candidates, attentionArgs, cancellationToken)
            .ConfigureAwait(false);

        if (focusResult.IsSuccess)
        {
            context.SetState(focusResult.Value);
            InjectFocusSegment(context, focusResult.Value, effectiveOptions);
        }

        return VKResult.Success();
    }

    private static List<VKAttentionItem> CollectCandidates(
        VKPsycheContext context,
        VKAttentionArgs? args,
        VKAttentionOptions options)
    {
        var candidates = new List<VKAttentionItem>();

        // 1. Prompt segments (Directives / Safety / Contextual segments)
        var segments = context.Segments;
        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            var content = segment.Payload.Content;
            if (string.IsNullOrWhiteSpace(content))
            {
                continue;
            }

            var tagName = segment.Coordinates.TagName;
            if (string.Equals(tagName, "attention_focus", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tagName, "intent_context", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tagName, "pragmatic_appraisal", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tagName, "persona", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var isMandatory = IsMandatorySegment(segment.Coordinates);
            var source = isMandatory
                ? "Directive"
                : (!string.IsNullOrWhiteSpace(tagName) ? tagName : "Context");
            var score = isMandatory
                ? 1.0
                : Math.Clamp(0.5 + (segment.Coordinates.DepthPriority / 2000.0), 0.5, 0.99);

            candidates.Add(new VKAttentionItem
            {
                Id = $"segment:{source}:{i}",
                Source = source,
                Content = content,
                SaliencyScore = score,
                IsMandatory = isMandatory
            });
        }

        // 2. Knowledge candidates collected prior to KnowledgeFinalizer
        var knowledgeState = context.State<VKKnowledgeCandidatesState>();
        if (knowledgeState is { Candidates.Count: > 0 })
        {
            foreach (var entry in knowledgeState.Candidates)
            {
                if (string.IsNullOrWhiteSpace(entry.Payload.Content))
                {
                    continue;
                }

                candidates.Add(new VKAttentionItem
                {
                    Id = $"knowledge:{entry.Id}",
                    Source = "Knowledge",
                    Content = entry.Payload.Content,
                    SaliencyScore = entry.TriggerType == VKKnowledgeTriggerType.Constant ? 0.85 : 0.70,
                    IsMandatory = false,
                    Rationale = entry.Name
                });
            }
        }

        // 3. Recent conversational Echoes
        if (options.IncludeRecentEchoes && options.MaxEchoCandidates > 0 && context.Echoes.Count > 0)
        {
            var start = Math.Max(0, context.Echoes.Count - options.MaxEchoCandidates);
            var total = context.Echoes.Count - start;
            for (var i = start; i < context.Echoes.Count; i++)
            {
                var echo = context.Echoes[i];
                if (string.IsNullOrWhiteSpace(echo.Content))
                {
                    continue;
                }

                var recencyRatio = total <= 1 ? 1.0 : (double)(i - start) / (total - 1);
                var score = Math.Clamp(0.55 + (recencyRatio * 0.20), 0.55, 0.75);

                candidates.Add(new VKAttentionItem
                {
                    Id = $"echo:{echo.TurnIndex}:{i}",
                    Source = "History",
                    Content = echo.Content,
                    SaliencyScore = score,
                    IsMandatory = false
                });
            }
        }

        // 4. Caller-supplied candidates
        if (args?.AdditionalCandidates is { Count: > 0 } extra)
        {
            candidates.AddRange(extra);
        }

        return candidates;
    }

    private static bool IsMandatorySegment(VKPromptCoordinates coordinates)
    {
        if (coordinates.RelativeDepth == VKPromptRelativeDepth.BeforeDirective)
        {
            return true;
        }

        var tag = coordinates.TagName;
        return string.Equals(tag, "system_directive", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "safety", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "constitution", StringComparison.OrdinalIgnoreCase);
    }

    private static void InjectFocusSegment(
        VKPsycheContext context,
        VKAttentionFocus focus,
        VKAttentionOptions options)
    {
        if (!options.EnablePromptInjection)
        {
            return;
        }

        if (focus.MandatoryItems.Count == 0 && focus.FocusedItems.Count == 0)
        {
            return;
        }

        var content = AttentionPromptFormatter.Format(focus);
        context.AddSegment(new VKPromptSegment
        {
            Coordinates = new VKPromptCoordinates
            {
                TagName = "attention_focus",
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
