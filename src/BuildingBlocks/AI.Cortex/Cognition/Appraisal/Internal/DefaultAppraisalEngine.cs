using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Cognition.Appraisal.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Appraisal.Internal;

/// <summary>
/// Default single-turn pragmatic appraisal engine routed strictly through <see cref="IVKStructuredOutputProcessor"/>
/// (Eidos seam) with <see cref="TimeProvider"/> SLA timeouts and graceful degradation ([CTX-01], [CTX-08], [CTX-09]).
/// </summary>
internal sealed class DefaultAppraisalEngine : IVKAppraisalEngine
{
    private readonly IVKChatEngine _chatEngine;
    private readonly VKAppraisalOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DefaultAppraisalEngine> _logger;
    private readonly IVKStructuredOutputProcessor? _structuredOutputProcessor;

    public DefaultAppraisalEngine(
        IVKChatEngine chatEngine,
        VKAppraisalOptions options,
        TimeProvider timeProvider,
        ILogger<DefaultAppraisalEngine> logger,
        IVKStructuredOutputProcessor? structuredOutputProcessor = null)
    {
        _chatEngine = VKGuard.NotNull(chatEngine);
        _options = VKGuard.NotNull(options);
        _timeProvider = VKGuard.NotNull(timeProvider);
        _logger = VKGuard.NotNull(logger);
        _structuredOutputProcessor = structuredOutputProcessor;
    }

    /// <inheritdoc />
    public async Task<VKResult<VKAppraisal>> AppraiseAsync(
        string input,
        VKIntentContext? intent = null,
        VKAppraisalArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(input);
        cancellationToken.ThrowIfCancellationRequested();

        var effectiveOptions = args.Merge(_options);
        if (!effectiveOptions.Enabled)
        {
            return VKResult.Success(NeutralFallback("Disabled"));
        }

        var startTimestamp = _timeProvider.GetTimestamp();
        var timeout = TimeSpan.FromMilliseconds(effectiveOptions.TimeoutMs);

        using var timeoutCts = new CancellationTokenSource(timeout, _timeProvider);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            var messages = BuildPromptMessages(input, intent, args, effectiveOptions);
            var chatArgs = ResolveChatArgs(args, effectiveOptions);

            if (effectiveOptions.PreferStructuredOutput && _structuredOutputProcessor is { IsConfigured: true })
            {
                var prepResult = await _structuredOutputProcessor
                    .PrepareAsync(VKStructuredOutputRequest.ForType<VKAppraisal>(), chatArgs, linkedCts.Token)
                    .ConfigureAwait(false);

                if (prepResult.IsSuccess)
                {
                    var prep = prepResult.Value;
                    var requestMessages = new List<VKChatMessage>(messages.Count + 2);
                    if (!string.IsNullOrWhiteSpace(prep.HeaderPromptInstruction))
                    {
                        requestMessages.Add(VKChatMessage.FromText(VKChatRole.System, prep.HeaderPromptInstruction));
                    }

                    requestMessages.AddRange(messages);

                    if (!string.IsNullOrWhiteSpace(prep.TailPromptInstruction))
                    {
                        requestMessages.Add(VKChatMessage.FromText(VKChatRole.User, prep.TailPromptInstruction));
                    }

                    var response = await _chatEngine
                        .SendAsync(requestMessages, prep.ProjectedChatArgs, linkedCts.Token)
                        .ConfigureAwait(false);

                    if (response.IsSuccess && !string.IsNullOrWhiteSpace(response.Value.Message.Content))
                    {
                        var completeResult = _structuredOutputProcessor.CompleteAs<VKAppraisal>(response.Value.Message.Content, prep);
                        if (completeResult.IsSuccess)
                        {
                            var normalized = Normalize(completeResult.Value, effectiveOptions, "LLM.StructuredSeam");
                            RecordCompletion(normalized, startTimestamp);
                            return VKResult.Success(normalized);
                        }

                        _logger.AppraisalFailed(completeResult.FirstError.Code);
                    }
                    else if (response.IsFailure)
                    {
                        _logger.AppraisalFailed(response.FirstError.Code);
                    }
                }
                else
                {
                    _logger.AppraisalFailed(prepResult.FirstError.Code);
                }
            }
            else if (effectiveOptions.PreferStructuredOutput)
            {
                var structuredResult = await _chatEngine
                    .SendStructuredAsync<VKAppraisal>(messages, chatArgs, linkedCts.Token)
                    .ConfigureAwait(false);

                if (structuredResult.IsSuccess)
                {
                    var normalized = Normalize(structuredResult.Value.Data, effectiveOptions, "LLM.NativeStructured");
                    RecordCompletion(normalized, startTimestamp);
                    return VKResult.Success(normalized);
                }

                _logger.AppraisalFailed(structuredResult.FirstError.Code);
            }
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            _logger.AppraisalTimeout(effectiveOptions.TimeoutMs);
            return VKResult.Success(NeutralFallback("Fallback.SLATimeout"));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.AppraisalFailed(ex.GetType().Name);
        }

        return VKResult.Success(NeutralFallback("Fallback.Degraded"));
    }

    private void RecordCompletion(VKAppraisal appraisal, long startTimestamp)
    {
        var source = appraisal.Source ?? "Unknown";
        var elapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;

        AppraisalDiagnostics.RecordAppraisalDuration(
            elapsedMs,
            source,
            !string.IsNullOrWhiteSpace(appraisal.UnstatedIntent));

        if (appraisal.PotentialRisks.Count > 0)
        {
            AppraisalDiagnostics.RecordRisksIdentified(appraisal.PotentialRisks.Count, source);
        }

        _logger.AppraisalCompleted(
            source,
            appraisal.AnticipatedOutcomes.Count,
            appraisal.PotentialRisks.Count,
            (long)elapsedMs);
    }

    private static VKAppraisal Normalize(VKAppraisal raw, VKAppraisalOptions options, string defaultSource)
    {
        var outcomes = new List<VKAppraisalOutcome>(raw.AnticipatedOutcomes.Count);
        foreach (var o in raw.AnticipatedOutcomes)
        {
            if (!string.IsNullOrWhiteSpace(o.Description))
            {
                outcomes.Add(o with { Likelihood = Math.Clamp(o.Likelihood, 0.0, 1.0) });
            }
        }

        var risks = new List<VKAppraisalRisk>();
        if (options.EnableRiskAnticipation)
        {
            foreach (var r in raw.PotentialRisks)
            {
                if (!string.IsNullOrWhiteSpace(r.Description))
                {
                    risks.Add(r with
                    {
                        Severity = string.IsNullOrWhiteSpace(r.Severity) ? "Medium" : r.Severity
                    });
                }
            }
        }

        return raw with
        {
            Summary = raw.Summary?.Trim() ?? string.Empty,
            UnstatedIntent = options.EnableTheoryOfMind ? raw.UnstatedIntent : null,
            AnticipatedOutcomes = outcomes,
            PotentialRisks = risks,
            Confidence = Math.Clamp(raw.Confidence, 0.0, 1.0),
            Source = string.IsNullOrWhiteSpace(raw.Source) ? defaultSource : raw.Source
        };
    }

    private static VKAppraisal NeutralFallback(string source) => new()
    {
        Summary = string.Empty,
        Confidence = 0.0,
        Source = source
    };

    private static List<VKChatMessage> BuildPromptMessages(
        string input,
        VKIntentContext? intent,
        VKAppraisalArgs? args,
        VKAppraisalOptions options)
    {
        string systemPrompt;
        if (!string.IsNullOrWhiteSpace(options.SystemPromptOverride))
        {
            systemPrompt = options.SystemPromptOverride;
        }
        else
        {
            var basePrompt = !string.IsNullOrWhiteSpace(options.BaseSystemPrompt)
                ? options.BaseSystemPrompt
                : AppraisalMetaPrompts.DefaultBaseSystemPrompt;

            systemPrompt = !string.IsNullOrWhiteSpace(options.Instruction)
                ? $"{basePrompt}\n\n[DOMAIN-SPECIFIC INSTRUCTIONS]\n{options.Instruction}"
                : basePrompt;
        }

        var messages = new List<VKChatMessage>
        {
            VKChatMessage.FromText(VKChatRole.System, systemPrompt)
        };

        if (args?.RecentHistory is { Count: > 0 } history && options.MaxHistoryMessages > 0)
        {
            var startIndex = Math.Max(0, history.Count - options.MaxHistoryMessages);
            for (var i = startIndex; i < history.Count; i++)
            {
                var turn = history[i];
                if (turn.Role != VKChatRole.System && !string.IsNullOrWhiteSpace(turn.Content))
                {
                    messages.Add(turn);
                }
            }
        }

        var userPayload = intent is null
            ? input
            : $"[Intent={intent.Intent}, Confidence={intent.Confidence:F2}, Emotion={intent.Emotion ?? "Neutral"}]\n{input}";

        messages.Add(VKChatMessage.FromText(VKChatRole.User, userPayload));
        return messages;
    }

    private static VKChatArgs? ResolveChatArgs(VKAppraisalArgs? args, VKAppraisalOptions options)
    {
        var baseArgs = args?.ChatArgs;
        var hasRoutingProfile = !string.IsNullOrWhiteSpace(options.RoutingProfile);
        var hasModelId = !string.IsNullOrWhiteSpace(options.ModelId);

        if (!hasRoutingProfile && !hasModelId)
        {
            return baseArgs;
        }

        var effective = baseArgs ?? new VKChatArgs();
        return effective with
        {
            RoutingProfile = hasRoutingProfile ? options.RoutingProfile : effective.RoutingProfile,
            ModelId = hasModelId ? options.ModelId : effective.ModelId
        };
    }
}
