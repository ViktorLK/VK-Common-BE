using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Cognition.Intent.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Intent.Internal;

/// <summary>
/// Default single-turn semantic intent router using <see cref="IVKStructuredOutputProcessor"/> seam,
/// <see cref="TimeProvider"/> SLA timeouts (with <c>BudgetShare</c>), Tokenics shared-input windowing,
/// and deterministic heuristic degradation without local circuit breakers ([CTX-09], [ADR-027]).
/// </summary>
internal sealed class DefaultIntentRouter : IVKIntentRouter
{
    private readonly IVKChatEngine _chatEngine;
    private readonly HeuristicIntentRouter _heuristicFallback;
    private readonly VKIntentOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DefaultIntentRouter> _logger;
    private readonly IVKStructuredOutputProcessor? _structuredOutputProcessor;
    private readonly IVKTokenCounter? _tokenCounter;
    private readonly IVKDecisionEngine? _decisionEngine;
    private readonly IVKAIRoutingPolicy? _routingPolicy;

    public DefaultIntentRouter(
        IVKChatEngine chatEngine,
        HeuristicIntentRouter heuristicFallback,
        VKIntentOptions options,
        TimeProvider timeProvider,
        ILogger<DefaultIntentRouter> logger,
        IVKStructuredOutputProcessor? structuredOutputProcessor = null,
        IVKTokenCounter? tokenCounter = null,
        IVKDecisionEngine? decisionEngine = null,
        IVKAIRoutingPolicy? routingPolicy = null)
    {
        _chatEngine = VKGuard.NotNull(chatEngine);
        _heuristicFallback = VKGuard.NotNull(heuristicFallback);
        _options = VKGuard.NotNull(options);
        _timeProvider = VKGuard.NotNull(timeProvider);
        _logger = VKGuard.NotNull(logger);
        _structuredOutputProcessor = structuredOutputProcessor;
        _tokenCounter = tokenCounter;
        _decisionEngine = decisionEngine;
        _routingPolicy = routingPolicy;
    }

    /// <inheritdoc />
    public Task<VKResult<VKIntentContext>> RouteAsync(
        string input,
        VKIntentArgs? args = null,
        CancellationToken cancellationToken = default)
        => RouteAsync<VKIntentContext>(input, args, cancellationToken);

    /// <inheritdoc />
    public async Task<VKResult<TIntent>> RouteAsync<TIntent>(
        string input,
        VKIntentArgs? args = null,
        CancellationToken cancellationToken = default) where TIntent : class, new()
    {
        VKGuard.NotNullOrWhiteSpace(input);
        cancellationToken.ThrowIfCancellationRequested();

        var effectiveOptions = args.Merge(_options);
        if (!effectiveOptions.Enabled)
        {
            return await ExecuteFallbackAsync<TIntent>(input, args, cancellationToken, "Disabled").ConfigureAwait(false);
        }

        var targetTypeName = typeof(TIntent).Name;
        var startTimestamp = _timeProvider.GetTimestamp();
        var timeout = TimeSpan.FromMilliseconds(effectiveOptions.ExtractionTimeoutMs);

        using var timeoutCts = new CancellationTokenSource(timeout, _timeProvider);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            var messages = BuildPromptMessages(input, args, effectiveOptions);
            var chatArgs = ResolveChatArgs(args, effectiveOptions);

            if (effectiveOptions.PreferStructuredOutput && _structuredOutputProcessor is { IsConfigured: true })
            {
                var prepResult = await _structuredOutputProcessor
                    .PrepareAsync(VKStructuredOutputRequest.ForType<TIntent>(), chatArgs, linkedCts.Token)
                    .ConfigureAwait(false);

                if (prepResult.IsSuccess)
                {
                    var prep = prepResult.Value;
                    var requestMessages = WrapWithSeamInstructions(messages, prep);

                    var response = await _chatEngine
                        .SendAsync(requestMessages, prep.ProjectedChatArgs, linkedCts.Token)
                        .ConfigureAwait(false);

                    if (response.IsSuccess && !string.IsNullOrWhiteSpace(response.Value.Message.Content))
                    {
                        var completeResult = _structuredOutputProcessor.CompleteAs<TIntent>(response.Value.Message.Content, prep);
                        if (completeResult.IsSuccess)
                        {
                            var stamped = StampIntentSource(completeResult.Value, "LLM.StructuredSeam");
                            RecordSuccess(targetTypeName, stamped, "LLM.StructuredSeam", startTimestamp);
                            return VKResult.Success(stamped);
                        }

                        _logger.IntentExtractionFailed(targetTypeName, completeResult.FirstError.Code);
                    }
                    else if (response.IsFailure)
                    {
                        _logger.IntentExtractionFailed(targetTypeName, response.FirstError.Code);
                    }
                }
                else
                {
                    _logger.IntentExtractionFailed(targetTypeName, prepResult.FirstError.Code);
                }
            }
            else if (effectiveOptions.PreferStructuredOutput)
            {
                var structuredResult = await _chatEngine
                    .SendStructuredAsync<TIntent>(messages, chatArgs, linkedCts.Token)
                    .ConfigureAwait(false);

                if (structuredResult.IsSuccess)
                {
                    var stamped = StampIntentSource(structuredResult.Value.Data, "LLM.NativeStructured");
                    RecordSuccess(targetTypeName, stamped, "LLM.NativeStructured", startTimestamp);
                    return VKResult.Success(stamped);
                }

                if (structuredResult.FirstError.Code == VKChatErrors.StructuredOutputNotSupported.Code)
                {
                    _logger.StructuredOutputFallback(targetTypeName);
                }
                else
                {
                    _logger.IntentExtractionFailed(targetTypeName, structuredResult.FirstError.Code);
                }
            }
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            _logger.IntentExtractionTimeout(effectiveOptions.ExtractionTimeoutMs, targetTypeName);
            return await ExecuteFallbackAsync<TIntent>(input, args, cancellationToken, "SLATimeout").ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.IntentExtractionFailed(targetTypeName, ex.GetType().Name);
        }

        return await ExecuteFallbackAsync<TIntent>(input, args, cancellationToken, "LLMFailure").ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<VKResult<VKIntentResult<TIntent>>> EvaluateAsync<TIntent>(
        string input,
        VKIntentArgs? args = null,
        CancellationToken cancellationToken = default) where TIntent : class, IVKIntentContract<TIntent>
    {
        VKGuard.NotNullOrWhiteSpace(input);
        cancellationToken.ThrowIfCancellationRequested();

        var plan = TIntent.Plan;
        var defaultIntent = TIntent.Default;
        var effectiveOptions = args.Merge(_options);
        var targetTypeName = typeof(TIntent).Name;
        var startTimestamp = _timeProvider.GetTimestamp();
        var preResolvedRoles = args?.PreResolvedRoles;

        if (!effectiveOptions.Enabled)
        {
            var disabledValue = preResolvedRoles is { Count: > 0 }
                ? plan.ApplyPreResolvedRoles(defaultIntent, preResolvedRoles)
                : defaultIntent;

            return VKResult.Success(BuildContractResult(disabledValue, new Dictionary<string, double>(), "Disabled", true, startTimestamp));
        }

        // Explicit strategy check: never silently downgrade Decisions without EscalateTo (BASE-04).
        var sourcePrefix = "LLM.StructuredSeam";
        var useDecisions = false;
        if (effectiveOptions.Strategy == VKIntentStrategy.Decisions)
        {
            if (_decisionEngine is not null)
            {
                useDecisions = true;
                sourcePrefix = "Decisions";
            }
            else if (effectiveOptions.EscalateTo == VKIntentStrategy.StructuredOutput)
            {
                _logger.IntentStrategyEscalated(
                    nameof(VKIntentStrategy.Decisions),
                    nameof(VKIntentStrategy.StructuredOutput),
                    targetTypeName);
                sourcePrefix = "LLM.Escalated.StructuredSeam";
            }
            else
            {
                return VKResult.Failure<VKIntentResult<TIntent>>(VKIntentErrors.DecisionsStrategyNotConfigured);
            }
        }

        var effectiveTimeout = ResolveSlaBudget(effectiveOptions, args?.RemainingTurnDeadline);
        if (effectiveTimeout <= TimeSpan.Zero)
        {
            var budgetValue = preResolvedRoles is { Count: > 0 }
                ? plan.ApplyPreResolvedRoles(defaultIntent, preResolvedRoles)
                : defaultIntent;

            return VKResult.Success(BuildContractResult(budgetValue, new Dictionary<string, double>(), "Fallback.BudgetExhausted", true, startTimestamp));
        }

        // Fast short-circuit if all questions & active generators are already satisfied by pre-resolved roles.
        if (preResolvedRoles is { Count: > 0 })
        {
            var preApplied = plan.ApplyPreResolvedRoles(defaultIntent, preResolvedRoles);
            var allQuestionsResolved = plan.Questions.All(q => q.Role != VKIntentRole.None && preResolvedRoles.ContainsKey(q.Role));
            var hasUnresolvedActiveGenerators = plan.Generators.Any(g =>
                plan.ShouldRunGenerator(g.PropertyName, preApplied)
                && (g.Role == VKIntentRole.None || !preResolvedRoles.ContainsKey(g.Role)));

            if (allQuestionsResolved && !hasUnresolvedActiveGenerators)
            {
                return VKResult.Success(BuildContractResult(preApplied, new Dictionary<string, double>(), "Ingress.PreResolved", false, startTimestamp));
            }
        }

        using var timeoutCts = new CancellationTokenSource(effectiveTimeout, _timeProvider);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            var sharedWindow = BuildBoundedSharedHistory(input, args, effectiveOptions);
            var chatArgs = ResolveChatArgs(args, effectiveOptions);
            var confidences = new Dictionary<string, double>(StringComparer.Ordinal);
            var current = defaultIntent;
            var usedFallback = false;

            // Stage 1: Closed-set decision pass
            if (plan.Questions.Count > 0)
            {
                var runStructuredStage1 = !useDecisions;
                if (useDecisions)
                {
                    VKAIRouteSelection? routeSelection = null;
                    if (_routingPolicy is { IsNoOp: false })
                    {
                        var routeResult = await _routingPolicy.SelectCandidateAsync(
                            new VKAIRouteRequest
                            {
                                Profile = effectiveOptions.RoutingProfile ?? "fast",
                                RequiresDecisions = true
                            },
                            linkedCts.Token).ConfigureAwait(false);

                        if (routeResult.IsFailure)
                        {
                            if (effectiveOptions.EscalateTo == VKIntentStrategy.StructuredOutput)
                            {
                                _logger.IntentStrategyEscalated(
                                    nameof(VKIntentStrategy.Decisions),
                                    nameof(VKIntentStrategy.StructuredOutput),
                                    targetTypeName);
                                sourcePrefix = "LLM.Escalated.StructuredSeam";
                                runStructuredStage1 = true;
                            }
                            else
                            {
                                return VKResult.Failure<VKIntentResult<TIntent>>(VKAIErrors.DecisionsNotSupported);
                            }
                        }
                        else
                        {
                            routeSelection = routeResult.Value;
                        }
                    }

                    if (!runStructuredStage1)
                    {
                        using (routeSelection)
                        {
                            var decisionRequest = BuildDecisionRequest(
                                plan.Questions,
                                sharedWindow,
                                input,
                                args?.ContextHint,
                                effectiveOptions,
                                routeSelection?.Candidate);
                            var decisionResult = await _decisionEngine!
                                .EvaluateAsync(decisionRequest, linkedCts.Token)
                                .ConfigureAwait(false);

                            if (decisionResult.IsSuccess)
                            {
                                current = plan.ApplyDecisionAnswers(current, decisionResult.Value.Answers, confidences);
                                if (preResolvedRoles is { Count: > 0 })
                                {
                                    current = plan.ApplyPreResolvedRoles(current, preResolvedRoles);
                                }

                                if (confidences.Count > 0)
                                {
                                    current = plan.ApplyFieldConfidenceFallback(current, confidences, out var anyFieldFallback);
                                    if (anyFieldFallback)
                                    {
                                        if (effectiveOptions.EscalateTo == VKIntentStrategy.StructuredOutput)
                                        {
                                            _logger.IntentStrategyEscalated(
                                                nameof(VKIntentStrategy.Decisions),
                                                nameof(VKIntentStrategy.StructuredOutput),
                                                targetTypeName);
                                            sourcePrefix = "LLM.Escalated.StructuredSeam";
                                            runStructuredStage1 = true;
                                        }
                                        else
                                        {
                                            usedFallback = true;
                                            _logger.IntentFieldConfidenceFallback(targetTypeName);
                                        }
                                    }
                                }
                            }
                            else
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                if (timeoutCts.IsCancellationRequested)
                                {
                                    return VKResult.Success(BuildTimeoutFallbackResult(
                                        plan,
                                        defaultIntent,
                                        preResolvedRoles,
                                        effectiveTimeout,
                                        targetTypeName,
                                        startTimestamp));
                                }

                                var isUnsupportedOrUnconfigured =
                                    decisionResult.FirstError.Code == VKAIErrors.DecisionsNotConfigured.Code ||
                                    decisionResult.FirstError.Code == VKAIErrors.DecisionsNotSupported.Code;

                                if (effectiveOptions.EscalateTo == VKIntentStrategy.StructuredOutput)
                                {
                                    _logger.IntentStrategyEscalated(
                                        nameof(VKIntentStrategy.Decisions),
                                        nameof(VKIntentStrategy.StructuredOutput),
                                        targetTypeName);
                                    sourcePrefix = "LLM.Escalated.StructuredSeam";
                                    runStructuredStage1 = true;
                                }
                                else if (isUnsupportedOrUnconfigured)
                                {
                                    return VKResult.Failure<VKIntentResult<TIntent>>(decisionResult.FirstError);
                                }
                                else
                                {
                                    var fallbackVal = preResolvedRoles is { Count: > 0 }
                                        ? plan.ApplyPreResolvedRoles(defaultIntent, preResolvedRoles)
                                        : defaultIntent;

                                    return VKResult.Success(BuildContractResult(fallbackVal, confidences, "Fallback.DecisionsFailure", true, startTimestamp));
                                }
                            }
                        }
                    }
                }

                if (runStructuredStage1)
                {
                    var decisionSystemPrompt = BuildContractSystemPrompt(plan.DecisionPromptBlock, effectiveOptions);
                    var decisionMessages = BuildContractMessages(decisionSystemPrompt, sharedWindow, input, args?.ContextHint);

                    var decisionEnvelope = await ExecuteStructuredEnvelopeAsync<TIntent>(
                        decisionMessages,
                        chatArgs,
                        effectiveOptions,
                        targetTypeName,
                        linkedCts.Token).ConfigureAwait(false);

                    if (decisionEnvelope is null)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (timeoutCts.IsCancellationRequested)
                        {
                            return VKResult.Success(BuildTimeoutFallbackResult(
                                plan,
                                defaultIntent,
                                preResolvedRoles,
                                effectiveTimeout,
                                targetTypeName,
                                startTimestamp));
                        }

                        var fallbackVal = preResolvedRoles is { Count: > 0 }
                            ? plan.ApplyPreResolvedRoles(defaultIntent, preResolvedRoles)
                            : defaultIntent;

                        return VKResult.Success(BuildContractResult(fallbackVal, confidences, "Fallback.LLMFailure", true, startTimestamp));
                    }

                    current = decisionEnvelope.Intent ?? defaultIntent;
                    if (decisionEnvelope.Confidences is { Count: > 0 })
                    {
                        foreach (var kv in decisionEnvelope.Confidences)
                        {
                            confidences[kv.Key] = Math.Clamp(kv.Value, 0.0, 1.0);
                        }
                    }

                    if (preResolvedRoles is { Count: > 0 })
                    {
                        current = plan.ApplyPreResolvedRoles(current, preResolvedRoles);
                    }

                    if (confidences.Count > 0)
                    {
                        current = plan.ApplyFieldConfidenceFallback(current, confidences, out var anyFieldFallback);
                        if (anyFieldFallback)
                        {
                            usedFallback = true;
                            _logger.IntentFieldConfidenceFallback(targetTypeName);
                        }
                    }
                }
            }
            else if (preResolvedRoles is { Count: > 0 })
            {
                current = plan.ApplyPreResolvedRoles(current, preResolvedRoles);
            }

            // Stage 2: Conditional generative pass (only when reply gate != false and When condition holds)
            var shouldReply = plan.GetReplyGate(current) ?? true;
            if (shouldReply && plan.Generators.Count > 0)
            {
                var activeGenerators = new List<VKIntentGenerateSpec>();
                var executedNames = new HashSet<string>(StringComparer.Ordinal);

                foreach (var gen in plan.Generators)
                {
                    var isPreResolved = gen.Role != VKIntentRole.None
                        && preResolvedRoles is not null
                        && preResolvedRoles.ContainsKey(gen.Role);

                    if (!isPreResolved && plan.ShouldRunGenerator(gen.PropertyName, current))
                    {
                        activeGenerators.Add(gen);
                        executedNames.Add(gen.PropertyName);
                    }
                }

                if (activeGenerators.Count > 0)
                {
                    var generateBlock = BuildFilteredGenerateBlock(activeGenerators);
                    var genSystemPrompt = BuildContractSystemPrompt(generateBlock, effectiveOptions);
                    var genMessages = BuildContractMessages(genSystemPrompt, sharedWindow, input, args?.ContextHint);

                    var genEnvelope = await ExecuteStructuredEnvelopeAsync<TIntent>(
                        genMessages,
                        chatArgs,
                        effectiveOptions,
                        targetTypeName,
                        linkedCts.Token).ConfigureAwait(false);

                    if (genEnvelope?.Intent is not null)
                    {
                        current = plan.MergeGeneratedFields(current, genEnvelope.Intent, executedNames);
                    }
                    else
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (timeoutCts.IsCancellationRequested)
                        {
                            return VKResult.Success(BuildTimeoutFallbackResult(
                                plan,
                                defaultIntent,
                                preResolvedRoles,
                                effectiveTimeout,
                                targetTypeName,
                                startTimestamp));
                        }

                        usedFallback = true;
                    }
                }
            }

            var elapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            IntentDiagnostics.RecordExtractionDuration(elapsedMs, sourcePrefix, targetTypeName);
            IntentDiagnostics.RecordExtraction(1, sourcePrefix, targetTypeName);
            _logger.IntentExtracted(targetTypeName, 1.0, sourcePrefix, (long)elapsedMs);

            return VKResult.Success(new VKIntentResult<TIntent>
            {
                Value = current,
                FieldConfidences = confidences,
                Source = sourcePrefix,
                UsedFallback = usedFallback,
                ElapsedMs = elapsedMs
            });
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return VKResult.Success(BuildTimeoutFallbackResult(
                plan,
                defaultIntent,
                preResolvedRoles,
                effectiveTimeout,
                targetTypeName,
                startTimestamp));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.IntentExtractionFailed(targetTypeName, ex.GetType().Name);
            var fallbackVal = preResolvedRoles is { Count: > 0 }
                ? plan.ApplyPreResolvedRoles(defaultIntent, preResolvedRoles)
                : defaultIntent;

            return VKResult.Success(BuildContractResult(fallbackVal, new Dictionary<string, double>(), "Fallback.LLMFailure", true, startTimestamp));
        }
    }

    private async Task<VKIntentStructuredEnvelope<TIntent>?> ExecuteStructuredEnvelopeAsync<TIntent>(
        List<VKChatMessage> messages,
        VKChatArgs? chatArgs,
        VKIntentOptions options,
        string targetTypeName,
        CancellationToken cancellationToken) where TIntent : class
    {
        if (options.PreferStructuredOutput && _structuredOutputProcessor is { IsConfigured: true })
        {
            var prepResult = await _structuredOutputProcessor
                .PrepareAsync(VKStructuredOutputRequest.ForType<VKIntentStructuredEnvelope<TIntent>>(), chatArgs, cancellationToken)
                .ConfigureAwait(false);

            if (prepResult.IsSuccess)
            {
                var prep = prepResult.Value;
                var requestMessages = WrapWithSeamInstructions(messages, prep);

                var response = await _chatEngine
                    .SendAsync(requestMessages, prep.ProjectedChatArgs, cancellationToken)
                    .ConfigureAwait(false);

                if (response.IsSuccess && !string.IsNullOrWhiteSpace(response.Value.Message.Content))
                {
                    var completeResult = _structuredOutputProcessor
                        .CompleteAs<VKIntentStructuredEnvelope<TIntent>>(response.Value.Message.Content, prep);
                    if (completeResult.IsSuccess)
                    {
                        return completeResult.Value;
                    }

                    _logger.IntentExtractionFailed(targetTypeName, completeResult.FirstError.Code);
                }
                else if (response.IsFailure)
                {
                    _logger.IntentExtractionFailed(targetTypeName, response.FirstError.Code);
                }
            }
            else
            {
                _logger.IntentExtractionFailed(targetTypeName, prepResult.FirstError.Code);
            }

            return null;
        }

        var structuredResult = await _chatEngine
            .SendStructuredAsync<VKIntentStructuredEnvelope<TIntent>>(messages, chatArgs, cancellationToken)
            .ConfigureAwait(false);

        if (structuredResult.IsSuccess)
        {
            return structuredResult.Value.Data;
        }

        if (structuredResult.FirstError.Code == VKChatErrors.StructuredOutputNotSupported.Code)
        {
            _logger.StructuredOutputFallback(targetTypeName);
        }
        else
        {
            _logger.IntentExtractionFailed(targetTypeName, structuredResult.FirstError.Code);
        }

        return null;
    }

    private VKIntentResult<TIntent> BuildTimeoutFallbackResult<TIntent>(
        IVKIntentPlan<TIntent> plan,
        TIntent defaultIntent,
        IReadOnlyDictionary<VKIntentRole, object>? preResolvedRoles,
        TimeSpan effectiveTimeout,
        string targetTypeName,
        long startTimestamp) where TIntent : class, IVKIntentContract<TIntent>
    {
        _logger.IntentExtractionTimeout((int)effectiveTimeout.TotalMilliseconds, targetTypeName);
        var fallbackVal = preResolvedRoles is { Count: > 0 }
            ? plan.ApplyPreResolvedRoles(defaultIntent, preResolvedRoles)
            : defaultIntent;

        return BuildContractResult(fallbackVal, new Dictionary<string, double>(), "Fallback.SLATimeout", true, startTimestamp);
    }

    private VKIntentResult<TIntent> BuildContractResult<TIntent>(
        TIntent value,
        IReadOnlyDictionary<string, double> confidences,
        string source,
        bool usedFallback,
        long startTimestamp) where TIntent : class
    {
        var elapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
        IntentDiagnostics.RecordExtraction(1, source, typeof(TIntent).Name);

        return new VKIntentResult<TIntent>
        {
            Value = value,
            FieldConfidences = confidences,
            Source = source,
            UsedFallback = usedFallback,
            ElapsedMs = elapsedMs
        };
    }

    private static TimeSpan ResolveSlaBudget(VKIntentOptions options, TimeSpan? remainingTurnDeadline)
    {
        var maxTimeout = TimeSpan.FromMilliseconds(Math.Max(1, options.ExtractionTimeoutMs));
        if (remainingTurnDeadline is not { } remaining)
        {
            return maxTimeout;
        }

        if (remaining <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        var share = Math.Clamp(options.BudgetShare, 0.01, 1.0);
        var sharedMs = Math.Max(1.0, remaining.TotalMilliseconds * share);
        var sharedBudget = TimeSpan.FromMilliseconds(sharedMs);
        return sharedBudget < maxTimeout ? sharedBudget : maxTimeout;
    }

    private List<VKChatMessage> BuildBoundedSharedHistory(string input, VKIntentArgs? args, VKIntentOptions options)
    {
        var result = new List<VKChatMessage>();
        if (args?.RecentHistory is not { Count: > 0 } history || options.SharedInputTurns <= 0)
        {
            return result;
        }

        var maxTurns = options.SharedInputTurns;
        var startIndex = Math.Max(0, history.Count - maxTurns);
        var candidates = new List<VKChatMessage>(history.Count - startIndex);

        for (var i = startIndex; i < history.Count; i++)
        {
            var turn = history[i];
            if (turn.Role != VKChatRole.System && !string.IsNullOrWhiteSpace(turn.Content))
            {
                candidates.Add(turn);
            }
        }

        if (candidates.Count == 0)
        {
            return result;
        }

        var budget = Math.Max(1, options.MaxInputTokens);
        var tokenModelId = options.Strategy == VKIntentStrategy.Decisions
            ? (options.DecisionModelId ?? options.GenerationModelId)
            : options.GenerationModelId;
        var usedTokens = EstimateTokens(input, tokenModelId);

        // Walk backwards from most recent turn so newer context survives token pruning.
        var kept = new List<VKChatMessage>(candidates.Count);
        for (var i = candidates.Count - 1; i >= 0; i--)
        {
            var msg = candidates[i];
            var msgTokens = EstimateTokens(msg.Content!, tokenModelId);
            if (usedTokens + msgTokens > budget)
            {
                break;
            }

            usedTokens += msgTokens;
            kept.Add(msg);
        }

        kept.Reverse();
        return kept;
    }

    private int EstimateTokens(string text, string? modelId)
    {
        if (_tokenCounter is not null)
        {
            return Math.Max(1, _tokenCounter.CountTokens(text, modelId));
        }

        return Math.Max(1, (text.Length + 3) / 4);
    }

    private static string BuildContractSystemPrompt(string contractBlock, VKIntentOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.SystemPromptOverride))
        {
            return string.IsNullOrWhiteSpace(contractBlock)
                ? options.SystemPromptOverride
                : $"{options.SystemPromptOverride}\n\n{contractBlock}";
        }

        var sb = new StringBuilder(512);
        var basePrompt = !string.IsNullOrWhiteSpace(options.BaseSystemPrompt)
            ? options.BaseSystemPrompt
            : IntentMetaPrompts.DefaultBaseSystemPrompt;

        sb.Append(basePrompt);

        if (!string.IsNullOrWhiteSpace(contractBlock))
        {
            sb.Append("\n\n").Append(contractBlock);
        }

        if (!string.IsNullOrWhiteSpace(options.Instruction))
        {
            sb.Append("\n\n[DOMAIN-SPECIFIC INSTRUCTIONS]\n").Append(options.Instruction);
        }

        return sb.ToString();
    }

    private static string BuildFilteredGenerateBlock(IReadOnlyList<VKIntentGenerateSpec> activeGenerators)
    {
        var sb = new StringBuilder(256);
        sb.AppendLine("[INTENT GENERATIVE FIELDS]");
        foreach (var g in activeGenerators)
        {
            sb.Append("- ").Append(g.PropertyName).Append(": ").AppendLine(g.Instructions);
        }
        return sb.ToString().TrimEnd();
    }

    private static List<VKChatMessage> BuildContractMessages(
        string systemPrompt,
        List<VKChatMessage> boundedHistory,
        string input,
        string? contextHint)
    {
        var messages = new List<VKChatMessage>(boundedHistory.Count + 2)
        {
            VKChatMessage.FromText(VKChatRole.System, systemPrompt)
        };

        for (var i = 0; i < boundedHistory.Count; i++)
        {
            messages.Add(boundedHistory[i]);
        }

        var userText = string.IsNullOrWhiteSpace(contextHint)
            ? input
            : $"[CONTEXT HINT]\n{contextHint}\n\n[USER INPUT]\n{input}";

        messages.Add(VKChatMessage.FromText(VKChatRole.User, userText));
        return messages;
    }

    private static List<VKChatMessage> WrapWithSeamInstructions(
        List<VKChatMessage> messages,
        VKStructuredOutputPreparation prep)
    {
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

        return requestMessages;
    }

    private void RecordSuccess<TIntent>(string targetTypeName, TIntent value, string source, long startTimestamp)
    {
        var elapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
        var confidence = value is VKIntentContext ctx ? ctx.Confidence : 1.0;

        IntentDiagnostics.RecordExtractionDuration(elapsedMs, source, targetTypeName);
        IntentDiagnostics.RecordExtraction(1, source, targetTypeName);
        _logger.IntentExtracted(targetTypeName, confidence, source, (long)elapsedMs);
    }

    private async Task<VKResult<TIntent>> ExecuteFallbackAsync<TIntent>(
        string input,
        VKIntentArgs? args,
        CancellationToken cancellationToken,
        string fallbackReason) where TIntent : class, new()
    {
        var fallbackSource = $"Heuristic.{fallbackReason}";
        IntentDiagnostics.RecordExtraction(1, fallbackSource, typeof(TIntent).Name);

        if (typeof(TIntent) == typeof(VKIntentContext))
        {
            var result = await _heuristicFallback.RouteAsync(input, args, cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                return (VKResult<TIntent>)(object)VKResult.Success(result.Value with { Source = fallbackSource });
            }

            return (VKResult<TIntent>)(object)VKResult.Success(new VKIntentContext
            {
                Intent = VKIntent.Chat,
                Confidence = 0.5,
                ShouldRespond = true,
                Complexity = "Simple",
                Urgency = "Medium",
                RequiresKnowledge = false,
                SafetyCategory = "Safe",
                RefinedInput = input,
                SchemaVersion = 1,
                Source = $"DefaultFallback.{fallbackReason}"
            });
        }

        return VKResult.Success(new TIntent());
    }

    private static TIntent StampIntentSource<TIntent>(TIntent value, string source)
    {
        if (value is VKIntentContext ctx && string.IsNullOrWhiteSpace(ctx.Source))
        {
            return (TIntent)(object)(ctx with { Source = source });
        }

        return value;
    }

    private static List<VKChatMessage> BuildPromptMessages(string input, VKIntentArgs? args, VKIntentOptions options)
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
                : IntentMetaPrompts.DefaultBaseSystemPrompt;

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

        messages.Add(VKChatMessage.FromText(VKChatRole.User, input));
        return messages;
    }

    private static VKChatArgs? ResolveChatArgs(VKIntentArgs? args, VKIntentOptions options)
    {
        var baseArgs = args?.ChatArgs;
        var hasRoutingProfile = !string.IsNullOrWhiteSpace(options.RoutingProfile);
        var hasGenerationModelId = !string.IsNullOrWhiteSpace(options.GenerationModelId);

        if (!hasRoutingProfile && !hasGenerationModelId)
        {
            return baseArgs;
        }

        var effective = baseArgs ?? new VKChatArgs();
        return effective with
        {
            RoutingProfile = hasRoutingProfile ? options.RoutingProfile : effective.RoutingProfile,
            ModelId = hasGenerationModelId ? options.GenerationModelId : effective.ModelId
        };
    }

    private static VKDecisionRequest BuildDecisionRequest(
        IReadOnlyList<VKIntentQuestionSpec> questions,
        List<VKChatMessage> sharedWindow,
        string input,
        string? contextHint,
        VKIntentOptions options,
        VKAIRouteCandidate? candidate)
    {
        var decisionQuestions = new List<VKDecisionQuestion>(questions.Count);
        foreach (var q in questions)
        {
            var choices = q.Choices.Count == 0
                ? []
                : q.Choices.Select(static c => new VKDecisionChoiceOption
                {
                    Key = c.Name,
                    Description = c.Description
                }).ToList();

            decisionQuestions.Add(new VKDecisionQuestion
            {
                Name = q.PropertyName,
                Type = q.Kind switch
                {
                    VKIntentKind.YesNo => VKDecisionQuestionType.YesNo,
                    VKIntentKind.Choice => VKDecisionQuestionType.Choice,
                    VKIntentKind.Score => VKDecisionQuestionType.Score,
                    _ => VKDecisionQuestionType.YesNo
                },
                Instructions = q.Instructions,
                Choices = choices
            });
        }

        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(options.Instruction))
        {
            sb.AppendLine("[INSTRUCTIONS]").AppendLine(options.Instruction).AppendLine();
        }

        if (!string.IsNullOrWhiteSpace(contextHint))
        {
            sb.AppendLine("[CONTEXT HINT]").AppendLine(contextHint).AppendLine();
        }

        if (sharedWindow.Count > 0)
        {
            sb.AppendLine("[RECENT TURNS]");
            foreach (var turn in sharedWindow)
            {
                sb.Append(turn.Role).Append(": ").AppendLine(turn.Content);
            }
            sb.AppendLine();
        }

        sb.AppendLine("[CURRENT INPUT]").Append(input);

        return new VKDecisionRequest
        {
            Input = sb.ToString(),
            Questions = decisionQuestions,
            Candidate = candidate,
            ModelId = options.DecisionModelId
        };
    }
}
