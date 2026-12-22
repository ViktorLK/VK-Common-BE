using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI;
using VK.Blocks.AI.Cortex.Common.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.Cortex.TurnOrchestration.Internal;

/// <summary>
/// Default industrial implementation of <see cref="IVKChatTurnOrchestrator"/>.
/// Pure pipeline coordinator receiving pre-resolved <see cref="VKChatTurnRequest"/> from App layers.
/// Follows AP.01, CS.01, CS.03, CS.06, CS.07, OR.01, OR.03, CTX-01, CTX-04.
/// </summary>
internal sealed class DefaultChatTurnOrchestrator : IVKChatTurnOrchestrator
{
    private readonly IVKPsychePipeline _psychePipeline;
    private readonly IVKCortexCorrelationAccessor _correlationAccessor;
    private readonly IVKGuidGenerator _guidGenerator;
    private readonly TimeProvider _timeProvider;
    private readonly IVKJsonSerializer _jsonSerializer;
    private readonly VKTurnOrchestrationOptions _options;
    private readonly ILogger<DefaultChatTurnOrchestrator> _logger;
    private readonly IVKResilienceExecutor _resilienceExecutor;
    private readonly IVKPolicyRegistry? _policyRegistry;
    private readonly VKAIOptions? _aiOptions;
    private readonly IVKTurnIdempotencyStore? _idempotencyStore;
    private readonly IVKStructuredOutputProcessor? _structuredOutputProcessor;
    private readonly IVKAIAuditSink? _auditSink;

    public DefaultChatTurnOrchestrator(
        IVKPsychePipeline psychePipeline,
        IVKCortexCorrelationAccessor correlationAccessor,
        IVKGuidGenerator guidGenerator,
        TimeProvider timeProvider,
        IVKJsonSerializer jsonSerializer,
        VKTurnOrchestrationOptions options,
        ILogger<DefaultChatTurnOrchestrator> logger,
        IVKResilienceExecutor resilienceExecutor,
        IVKPolicyRegistry? policyRegistry = null,
        VKAIOptions? aiOptions = null,
        IVKTurnIdempotencyStore? idempotencyStore = null,
        IVKStructuredOutputProcessor? structuredOutputProcessor = null,
        IVKAIAuditSink? auditSink = null)
    {
        _psychePipeline = VKGuard.NotNull(psychePipeline); // [AP.01]
        _correlationAccessor = VKGuard.NotNull(correlationAccessor); // [AP.01]
        _guidGenerator = VKGuard.NotNull(guidGenerator); // [AP.01]
        _timeProvider = VKGuard.NotNull(timeProvider); // [AP.01] [CS.06]
        _jsonSerializer = VKGuard.NotNull(jsonSerializer); // [AP.01]
        _options = VKGuard.NotNull(options); // [AP.01]
        _logger = VKGuard.NotNull(logger); // [AP.01]
        _resilienceExecutor = VKGuard.NotNull(resilienceExecutor); // [AP.01]
        _policyRegistry = policyRegistry;
        _aiOptions = aiOptions;
        _idempotencyStore = idempotencyStore;
        _structuredOutputProcessor = structuredOutputProcessor;
        _auditSink = auditSink;
    }

    /// <inheritdoc />
    public async Task<VKResult<VKChatTurnResult>> ProcessTurnAsync(
        VKChatTurnRequest request,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var explicitTurnId = request.PsycheRequest.GetArgs<VKChatArgs>()?.TurnId;
        if (_idempotencyStore is not null && !string.IsNullOrWhiteSpace(explicitTurnId))
        {
            var cached = await _idempotencyStore.TryGetAsync(explicitTurnId, cancellationToken).ConfigureAwait(false);
            if (cached is not null)
            {
                _logger.TurnIdempotencyHit(explicitTurnId, request.PsycheRequest.SessionId.ToString());
                return VKResult.Success(cached);
            }
        }

        var (correlationContext, traceId) = InitializeCorrelation(request);
        using var scope = _correlationAccessor.BeginScope(correlationContext);

        _logger.TurnOrchestrationStarted(request.PsycheRequest.SessionId.ToString(), traceId);

        var startTimestamp = _timeProvider.GetTimestamp(); // [CS.06]
        var defaultTimeout = ResolveDefaultTurnTimeout();
        var resiliencePolicy = ResolveResiliencePolicy(request, defaultTimeout);

        var executionResult = await ExecuteWithResilienceAsync(
            request,
            correlationContext,
            resiliencePolicy,
            defaultTimeout,
            cancellationToken).ConfigureAwait(false);
        var elapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds; // [CS.06]

        if (executionResult.IsFailure)
        {
            _logger.TurnOrchestrationFailed(request.PsycheRequest.SessionId.ToString(), traceId, executionResult.FirstError.Description);
            await TryEmitTurnAuditAsync(
                request,
                traceId,
                explicitTurnId,
                operationKind: "cortex.chat.turn",
                outcome: cancellationToken.IsCancellationRequested ? VKAIAuditOutcome.Cancelled : VKAIAuditOutcome.Failed,
                elapsedMs: elapsedMs,
                errorCode: executionResult.FirstError.Code).ConfigureAwait(false);
            return VKResult.Failure<VKChatTurnResult>(executionResult.Errors);
        }

        var psycheResponse = executionResult.Value;
        var content = psycheResponse.ChatResponse?.Message?.Content ?? string.Empty;
        var tokensUsed = psycheResponse.ChatResponse?.Usage?.TotalTokens ?? 0;

        _logger.TurnOrchestrationCompleted(request.PsycheRequest.SessionId.ToString(), traceId, elapsedMs, tokensUsed);

        var result = new VKChatTurnResult
        {
            Content = content,
            SessionId = request.PsycheRequest.SessionId,
            TraceId = traceId,
            TokensUsed = tokensUsed,
            ExecutionDurationMs = elapsedMs,
            ProfilingMetrics = psycheResponse.ProfilingMetrics,
            StructuredData = ExtractStructuredData(psycheResponse),
            AudioTranscript = psycheResponse.Metadata.TryGetValue(VKAfferentAudioConstants.TranscriptMetadataKey, out var transcriptObj)
                ? transcriptObj as VKAfferentAudioTranscript
                : null,
            AudioOutput = psycheResponse.Metadata.TryGetValue(VKEfferentAudioConstants.AudioOutputMetadataKey, out var audioObj)
                ? audioObj as VKEfferentAudioOutput
                : null
        };

        if (_idempotencyStore is not null && !string.IsNullOrWhiteSpace(explicitTurnId))
        {
            await _idempotencyStore.SaveAsync(explicitTurnId, result, cancellationToken).ConfigureAwait(false);
        }

        await TryEmitTurnAuditAsync(
            request,
            traceId,
            explicitTurnId,
            operationKind: "cortex.chat.turn",
            outcome: VKAIAuditOutcome.Succeeded,
            elapsedMs: elapsedMs,
            psycheResponse: psycheResponse,
            responseContent: content,
            structuredParseStatus: result.StructuredData is not null
                ? VKStructuredParseStatus.Succeeded
                : VKStructuredParseStatus.None).ConfigureAwait(false);

        return VKResult.Success(result);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<VKResult<VKChatTurnStreamingChunk>> ProcessTurnStreamingAsync(
        VKChatTurnRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var explicitTurnId = request.PsycheRequest.GetArgs<VKChatArgs>()?.TurnId;
        if (_idempotencyStore is not null && !string.IsNullOrWhiteSpace(explicitTurnId))
        {
            var cached = await _idempotencyStore.TryGetAsync(explicitTurnId, cancellationToken).ConfigureAwait(false);
            if (cached is not null)
            {
                _logger.TurnIdempotencyHit(explicitTurnId, request.PsycheRequest.SessionId.ToString());
                yield return VKResult.Success(new VKChatTurnStreamingChunk
                {
                    Delta = cached.Content,
                    SessionId = cached.SessionId,
                    TraceId = cached.TraceId,
                    IsFinal = true,
                    FinalResult = cached
                });
                yield break;
            }
        }

        var (correlationContext, traceId) = InitializeCorrelation(request);
        using var scope = _correlationAccessor.BeginScope(correlationContext);

        _logger.TurnOrchestrationStarted(request.PsycheRequest.SessionId.ToString(), traceId);

        var startTimestamp = _timeProvider.GetTimestamp(); // [CS.06]
        var effectiveTimeout = request.ResiliencePolicy?.Timeout?.Timeout ?? ResolveDefaultTurnTimeout();
        if (effectiveTimeout <= TimeSpan.Zero)
        {
            _logger.TurnOrchestrationFailed(request.PsycheRequest.SessionId.ToString(), traceId, VKAIErrors.Timeout.Description);
            yield return VKResult.Failure<VKChatTurnStreamingChunk>(VKAIErrors.Timeout);
            yield break;
        }

        using var timeoutCts = new CancellationTokenSource(effectiveTimeout, _timeProvider); // [CS.06]
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        var psycheRequest = PreparePsycheRequest(request, correlationContext);

        double? timeToFirstTokenMs = null;
        string? observedModelId = null;
        IAsyncEnumerator<VKResult<VKPsycheStreamingChunk>>? enumerator = null;
        try
        {
            enumerator = _psychePipeline
                .ExecuteStreamingAsync(psycheRequest, linkedCts.Token)
                .GetAsyncEnumerator(linkedCts.Token);

            while (true)
            {
                bool hasNext;
                VKResult<VKPsycheStreamingChunk> item;
                IReadOnlyList<VKError>? moveErrors = null;

                try
                {
                    hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false);
                    item = hasNext ? enumerator.Current : default!;
                }
                catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    moveErrors = [VKAIErrors.Timeout];
                    hasNext = false;
                    item = default!;
                }

                if (moveErrors is not null)
                {
                    var failedElapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
                    _logger.TurnOrchestrationFailed(request.PsycheRequest.SessionId.ToString(), traceId, moveErrors[0].Description);
                    await TryEmitTurnAuditAsync(
                        request,
                        traceId,
                        explicitTurnId,
                        operationKind: "cortex.chat.turn.stream",
                        outcome: VKAIAuditOutcome.Failed,
                        elapsedMs: failedElapsedMs,
                        timeToFirstTokenMs: timeToFirstTokenMs,
                        actualModelId: observedModelId,
                        errorCode: moveErrors[0].Code).ConfigureAwait(false);
                    yield return VKResult.Failure<VKChatTurnStreamingChunk>(moveErrors);
                    yield break;
                }

                if (!hasNext)
                {
                    yield break;
                }

                if (item.IsFailure)
                {
                    var failedElapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
                    _logger.TurnOrchestrationFailed(request.PsycheRequest.SessionId.ToString(), traceId, item.FirstError.Description);
                    await TryEmitTurnAuditAsync(
                        request,
                        traceId,
                        explicitTurnId,
                        operationKind: "cortex.chat.turn.stream",
                        outcome: cancellationToken.IsCancellationRequested ? VKAIAuditOutcome.Cancelled : VKAIAuditOutcome.Failed,
                        elapsedMs: failedElapsedMs,
                        timeToFirstTokenMs: timeToFirstTokenMs,
                        actualModelId: observedModelId,
                        errorCode: item.FirstError.Code).ConfigureAwait(false);
                    yield return VKResult.Failure<VKChatTurnStreamingChunk>(item.Errors);
                    yield break;
                }

                var chunk = item.Value;
                if (!string.IsNullOrWhiteSpace(chunk.ModelId))
                {
                    observedModelId = chunk.ModelId;
                }

                if (!chunk.IsFinal)
                {
                    if (timeToFirstTokenMs is null &&
                        (!string.IsNullOrEmpty(chunk.Delta) || !string.IsNullOrEmpty(chunk.ReasoningDelta)))
                    {
                        timeToFirstTokenMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
                    }

                    yield return VKResult.Success(new VKChatTurnStreamingChunk
                    {
                        Delta = chunk.Delta,
                        ReasoningDelta = chunk.ReasoningDelta,
                        SessionId = request.PsycheRequest.SessionId,
                        TraceId = traceId,
                        ModelId = chunk.ModelId,
                        IsFinal = false
                    });
                    continue;
                }

                var elapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds; // [CS.06]
                var finalResponse = chunk.FinalResponse;
                var content = finalResponse?.ChatResponse?.Message?.Content ?? string.Empty;
                var tokensUsed = finalResponse?.ChatResponse?.Usage?.TotalTokens
                    ?? chunk.Usage?.TotalTokens
                    ?? 0;

                _logger.TurnOrchestrationCompleted(request.PsycheRequest.SessionId.ToString(), traceId, elapsedMs, tokensUsed);

                var turnResult = new VKChatTurnResult
                {
                    Content = content,
                    SessionId = request.PsycheRequest.SessionId,
                    TraceId = traceId,
                    TokensUsed = tokensUsed,
                    ExecutionDurationMs = elapsedMs,
                    ProfilingMetrics = finalResponse?.ProfilingMetrics ?? new Dictionary<string, double>()
                };

                if (_idempotencyStore is not null && !string.IsNullOrWhiteSpace(explicitTurnId))
                {
                    await _idempotencyStore.SaveAsync(explicitTurnId, turnResult, cancellationToken).ConfigureAwait(false);
                }

                await TryEmitTurnAuditAsync(
                    request,
                    traceId,
                    explicitTurnId,
                    operationKind: "cortex.chat.turn.stream",
                    outcome: VKAIAuditOutcome.Succeeded,
                    elapsedMs: elapsedMs,
                    timeToFirstTokenMs: timeToFirstTokenMs,
                    psycheResponse: finalResponse,
                    usageOverride: chunk.Usage,
                    actualModelId: observedModelId,
                    responseContent: content).ConfigureAwait(false);

                yield return VKResult.Success(new VKChatTurnStreamingChunk
                {
                    Delta = chunk.Delta,
                    ReasoningDelta = chunk.ReasoningDelta,
                    SessionId = request.PsycheRequest.SessionId,
                    TraceId = traceId,
                    ModelId = chunk.ModelId,
                    IsFinal = true,
                    FinalResult = turnResult
                });
                yield break;
            }
        }
        finally
        {
            if (enumerator is not null)
            {
                try
                {
                    await enumerator.DisposeAsync().ConfigureAwait(false);
                }
                catch
                {
                    // Suppress disposal errors on stream abort.
                }
            }
        }
    }

    /// <inheritdoc />
    public async Task<VKResult<VKChatTurnResult<TDto>>> ProcessTurnAsync<TDto>(
        VKChatTurnRequest request,
        CancellationToken cancellationToken = default) where TDto : class
    {
        VKGuard.NotNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var explicitTurnId = request.PsycheRequest.GetArgs<VKChatArgs>()?.TurnId;
        if (_idempotencyStore is not null && !string.IsNullOrWhiteSpace(explicitTurnId))
        {
            var cached = await _idempotencyStore.TryGetAsync(explicitTurnId, cancellationToken).ConfigureAwait(false);
            if (cached is VKChatTurnResult<TDto> typedCached)
            {
                _logger.TurnIdempotencyHit(explicitTurnId, request.PsycheRequest.SessionId.ToString());
                return VKResult.Success(typedCached);
            }
        }

        var (correlationContext, traceId) = InitializeCorrelation(request);
        using var scope = _correlationAccessor.BeginScope(correlationContext);

        _logger.TurnOrchestrationStarted(request.PsycheRequest.SessionId.ToString(), traceId);

        var startTimestamp = _timeProvider.GetTimestamp(); // [CS.06]
        var defaultTimeout = ResolveDefaultTurnTimeout();
        var resiliencePolicy = ResolveResiliencePolicy(request, defaultTimeout);

        if (!_options.EnableStructuredOutput)
        {
            _logger.TurnOrchestrationFailed(request.PsycheRequest.SessionId.ToString(), traceId, VKAIErrors.StructuredOutputDisabled.Description);
            return VKResult.Failure<VKChatTurnResult<TDto>>(VKAIErrors.StructuredOutputDisabled);
        }

        if (_structuredOutputProcessor is { IsConfigured: false })
        {
            _logger.TurnOrchestrationFailed(request.PsycheRequest.SessionId.ToString(), traceId, VKAIErrors.StructuredOutputNotConfigured.Description);
            return VKResult.Failure<VKChatTurnResult<TDto>>(VKAIErrors.StructuredOutputNotConfigured);
        }

        if (request.PsycheRequest.GetArgs<VKStructuredOutputRequest>() is null)
        {
            request = request with
            {
                PsycheRequest = request.PsycheRequest.WithArgs(VKStructuredOutputRequest.ForType<TDto>())
            };
        }

        var executionResult = await ExecuteWithResilienceAsync(
            request,
            correlationContext,
            resiliencePolicy,
            defaultTimeout,
            cancellationToken).ConfigureAwait(false);
        var elapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds; // [CS.06]

        if (executionResult.IsFailure)
        {
            _logger.TurnOrchestrationFailed(request.PsycheRequest.SessionId.ToString(), traceId, executionResult.FirstError.Description);
            await TryEmitTurnAuditAsync(
                request,
                traceId,
                explicitTurnId,
                operationKind: "cortex.chat.turn.structured",
                outcome: cancellationToken.IsCancellationRequested ? VKAIAuditOutcome.Cancelled : VKAIAuditOutcome.Failed,
                elapsedMs: elapsedMs,
                contractName: typeof(TDto).Name,
                errorCode: executionResult.FirstError.Code).ConfigureAwait(false);
            return VKResult.Failure<VKChatTurnResult<TDto>>(executionResult.Errors);
        }

        var psycheResponse = executionResult.Value;
        var content = psycheResponse.ChatResponse?.Message?.Content ?? string.Empty;
        var tokensUsed = psycheResponse.ChatResponse?.Usage?.TotalTokens ?? 0;

        var boundDto = ResolveStructuredDto<TDto>(psycheResponse, content);
        if (boundDto is null)
        {
            var bindingError = VKCortexErrors.CreateDtoBindingFailed(typeof(TDto).Name);
            await TryEmitTurnAuditAsync(
                request,
                traceId,
                explicitTurnId,
                operationKind: "cortex.chat.turn.structured",
                outcome: VKAIAuditOutcome.ParseFailed,
                elapsedMs: elapsedMs,
                psycheResponse: psycheResponse,
                responseContent: content,
                contractName: typeof(TDto).Name,
                structuredParseStatus: VKStructuredParseStatus.Failed,
                errorCode: bindingError.Code).ConfigureAwait(false);
            return VKResult.Failure<VKChatTurnResult<TDto>>(bindingError);
        }

        _logger.TurnOrchestrationCompleted(request.PsycheRequest.SessionId.ToString(), traceId, elapsedMs, tokensUsed);

        var result = new VKChatTurnResult<TDto>
        {
            Content = content,
            SessionId = request.PsycheRequest.SessionId,
            TraceId = traceId,
            TokensUsed = tokensUsed,
            ExecutionDurationMs = elapsedMs,
            ProfilingMetrics = psycheResponse.ProfilingMetrics,
            StructuredData = boundDto,
            Value = boundDto
        };

        if (_idempotencyStore is not null && !string.IsNullOrWhiteSpace(explicitTurnId))
        {
            await _idempotencyStore.SaveAsync(explicitTurnId, result, cancellationToken).ConfigureAwait(false);
        }

        await TryEmitTurnAuditAsync(
            request,
            traceId,
            explicitTurnId,
            operationKind: "cortex.chat.turn.structured",
            outcome: VKAIAuditOutcome.Succeeded,
            elapsedMs: elapsedMs,
            psycheResponse: psycheResponse,
            responseContent: content,
            contractName: typeof(TDto).Name,
            structuredParseStatus: VKStructuredParseStatus.Succeeded).ConfigureAwait(false);

        return VKResult.Success(result);
    }

    private TDto? ResolveStructuredDto<TDto>(VKPsycheResponse psycheResponse, string content) where TDto : class
    {
        var hasStructuredEntry = false;

        if (psycheResponse.Metadata is { Count: > 0 }
            && psycheResponse.Metadata.TryGetValue(VKAIConstants.StructuredModelMetadataKey, out var modelObj)
            && modelObj is not null)
        {
            hasStructuredEntry = modelObj is IVKStructuredModelEnvelope || modelObj is TDto;
            var bound = modelObj as TDto ?? (modelObj as IVKStructuredModelEnvelope)?.RawModel as TDto;
            if (bound is not null)
            {
                return bound;
            }
        }

        if (!hasStructuredEntry && !string.IsNullOrWhiteSpace(content))
        {
            var trimmed = content.TrimStart();
            if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
            {
                try
                {
                    return _jsonSerializer.Deserialize<TDto>(content);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Non-JSON or incompatible raw JSON content safely handled via DtoBindingFailed.
                }
            }
        }

        return null;
    }

    private static object? ExtractStructuredData(VKPsycheResponse psycheResponse)
    {
        if (psycheResponse.Metadata is { Count: > 0 } &&
            psycheResponse.Metadata.TryGetValue(VKAIConstants.StructuredModelMetadataKey, out var raw) &&
            raw is not null)
        {
            return raw is IVKStructuredModelEnvelope env ? env.RawModel : raw;
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<VKResult<VKPsycheResponse>> PreviewPromptAsync(
        VKChatTurnRequest request,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var (correlationContext, _) = InitializeCorrelation(request);
        using var scope = _correlationAccessor.BeginScope(correlationContext);

        var psycheRequest = PreparePsycheRequest(request, correlationContext) with { WeaveOnly = true };

        return await _psychePipeline.ExecuteAsync(psycheRequest, cancellationToken).ConfigureAwait(false);
    }

    private (VKCortexCorrelationContext Context, string TraceId) InitializeCorrelation(VKChatTurnRequest request)
    {
        var traceId = !string.IsNullOrWhiteSpace(request.TraceId)
            ? request.TraceId
            : _guidGenerator.Create().ToString("N");

        var correlationContext = VKCortexCorrelationContext.Create(traceId, request.PsycheRequest.SessionId, _timeProvider); // [CS.06]
        return (correlationContext, traceId);
    }

    private async Task<VKResult<VKPsycheResponse>> ExecuteWithResilienceAsync(
        VKChatTurnRequest request,
        VKCortexCorrelationContext correlationContext,
        VKStepResiliencePolicy resiliencePolicy,
        TimeSpan defaultTimeout,
        CancellationToken cancellationToken)
    {
        var psycheRequest = PreparePsycheRequest(request, correlationContext);

        var profileName = string.IsNullOrWhiteSpace(resiliencePolicy.ProfileName)
            ? CortexConstants.Resilience.ChatCompletionProfile
            : resiliencePolicy.ProfileName;

        var profileTimeout = ResolveProfileTimeout(profileName, resiliencePolicy, defaultTimeout);
        var effectivePolicy = profileName == resiliencePolicy.ProfileName
            ? resiliencePolicy
            : resiliencePolicy.WithProfile(profileName);

        // Register a deadline-only pipeline (no turn-level retry or circuit breaker per OWN-TURN-TIME).
        if (_policyRegistry is not null && profileName != VKResiliencePipelines.Default)
        {
            _policyRegistry.GetOrAddPipeline(
                profileName,
                builder => builder.AddTotalTimeout(profileTimeout).Build());
        }

        if (request.ResiliencePolicy?.Timeout is { Timeout: var overrideTimeout } &&
            overrideTimeout != profileTimeout)
        {
            if (overrideTimeout <= TimeSpan.Zero)
            {
                return VKResult.Failure<VKPsycheResponse>(VKAIErrors.Timeout); // [CS.01]
            }

            using var timeoutCts = new CancellationTokenSource(overrideTimeout, _timeProvider); // [CS.06]
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

            try
            {
                var overrideResult = await effectivePolicy.ExecuteWithResilienceAsync(
                    ct => _psychePipeline.ExecuteAsync(psycheRequest, ct),
                    _resilienceExecutor,
                    linkedCts.Token).ConfigureAwait(false);

                if (overrideResult.IsFailure &&
                    timeoutCts.IsCancellationRequested &&
                    !cancellationToken.IsCancellationRequested)
                {
                    return VKResult.Failure<VKPsycheResponse>(VKAIErrors.Timeout); // [CS.01]
                }

                return overrideResult;
            }
            catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                return VKResult.Failure<VKPsycheResponse>(VKAIErrors.Timeout); // [CS.01]
            }
        }

        return await effectivePolicy.ExecuteWithResilienceAsync(
            ct => _psychePipeline.ExecuteAsync(psycheRequest, ct),
            _resilienceExecutor,
            cancellationToken).ConfigureAwait(false);
    }

    private static VKPsycheRequest PreparePsycheRequest(
        VKChatTurnRequest turnRequest,
        VKCortexCorrelationContext correlationContext)
    {
        var request = turnRequest.PsycheRequest;
        var existingChatArgs = request.GetArgs<VKChatArgs>();
        var effectiveTurnId = !string.IsNullOrWhiteSpace(existingChatArgs?.TurnId)
            ? existingChatArgs.TurnId
            : correlationContext.TraceId;
        var sessionKey = !request.SessionId.IsEmpty ? request.SessionId.ToString() : null;
        var effectiveAffinityKey = !string.IsNullOrWhiteSpace(existingChatArgs?.AffinityKey)
            ? existingChatArgs.AffinityKey
            : sessionKey ?? effectiveTurnId;
        var effectiveScopeKey = existingChatArgs?.ScopeKey
            ?? (!string.IsNullOrWhiteSpace(turnRequest.TenantId) ? new VKAIScopeKey(turnRequest.TenantId) : null);

        var existingTags = existingChatArgs?.CorrelationTags;
        var effectiveTags = (existingTags ?? new VKAICorrelationTags()) with
        {
            TraceId = !string.IsNullOrWhiteSpace(existingTags?.TraceId) ? existingTags.TraceId : correlationContext.TraceId,
            SessionId = !string.IsNullOrWhiteSpace(existingTags?.SessionId) ? existingTags.SessionId : sessionKey
        };

        var enrichedChatArgs = (existingChatArgs ?? new VKChatArgs()) with
        {
            TurnId = effectiveTurnId,
            AffinityKey = effectiveAffinityKey,
            ScopeKey = effectiveScopeKey,
            CorrelationTags = effectiveTags
        };

        var syncedRequest = string.IsNullOrWhiteSpace(request.CorrelationId)
            ? request with { CorrelationId = correlationContext.TraceId }
            : request;

        return syncedRequest
            .WithArgs(correlationContext)
            .WithArgs(enrichedChatArgs);
    }

    private TimeSpan ResolveDefaultTurnTimeout() =>
        _options.Timeout
        ?? _aiOptions?.TurnDeadline
        ?? CortexConstants.Resilience.DefaultChatTimeout;

    private static VKStepResiliencePolicy ResolveResiliencePolicy(VKChatTurnRequest request, TimeSpan defaultTimeout)
    {
        if (request.ResiliencePolicy is not null)
        {
            return request.ResiliencePolicy;
        }

        return VKCortexResilienceProfiles.CreateChatProfile(defaultTimeout);
    }

    private static TimeSpan ResolveProfileTimeout(
        string profileName,
        VKStepResiliencePolicy resiliencePolicy,
        TimeSpan defaultTimeout) =>
        profileName switch
        {
            CortexConstants.Resilience.ChatCompletionProfile => defaultTimeout,
            CortexConstants.Resilience.FastToolCallProfile => CortexConstants.Resilience.DefaultFastToolTimeout,
            VKResiliencePipelines.Default => defaultTimeout,
            _ => resiliencePolicy.Timeout?.Timeout ?? defaultTimeout
        };

    private async ValueTask TryEmitTurnAuditAsync(
        VKChatTurnRequest request,
        string traceId,
        string? explicitTurnId,
        string operationKind,
        VKAIAuditOutcome outcome,
        double elapsedMs,
        double? timeToFirstTokenMs = null,
        VKPsycheResponse? psycheResponse = null,
        VKAITokenUsage? usageOverride = null,
        string? actualModelId = null,
        string? responseContent = null,
        string? contractName = null,
        VKStructuredParseStatus structuredParseStatus = VKStructuredParseStatus.None,
        string? errorCode = null)
    {
        if (_auditSink is null)
        {
            return;
        }

        try
        {
            var chatArgs = request.PsycheRequest.GetArgs<VKChatArgs>();
            var structuredRequest = request.PsycheRequest.GetArgs<VKStructuredOutputRequest>();
            var usage = psycheResponse?.ChatResponse?.Usage ?? psycheResponse?.Usage ?? usageOverride;
            var tenantId = ResolveAuditTenantId(request, chatArgs);
            var auditId = _guidGenerator.Create();
            var sessionId = !request.PsycheRequest.SessionId.IsEmpty
                ? request.PsycheRequest.SessionId.ToString()
                : null;

            var record = new VKAIAuditRecord
            {
                AuditId = auditId,
                TenantId = tenantId,
                SubjectId = request.UserId,
                SessionId = sessionId,
                TurnId = !string.IsNullOrWhiteSpace(explicitTurnId) ? explicitTurnId : traceId,
                TraceId = traceId,
                SpanId = Activity.Current?.SpanId.ToString(),
                Origin = VKAIAuditOrigin.Chat,
                RecordKind = VKAIAuditRecordKind.Turn,
                OperationKind = operationKind,
                Provider = chatArgs?.Provider?.ToString(),
                RequestedModelId = chatArgs?.ModelId,
                ActualModelId = actualModelId
                    ?? psycheResponse?.ChatResponse?.Message?.ModelId
                    ?? chatArgs?.ModelId,
                InputTokens = usage?.InputTokens,
                OutputTokens = usage?.OutputTokens,
                EstimatedCost = usage?.EstimatedCost,
                DurationMs = elapsedMs,
                TimeToFirstTokenMs = timeToFirstTokenMs,
                FinishReason = psycheResponse?.ChatResponse?.FinishReason,
                Outcome = outcome,
                ErrorCode = errorCode,
                ContractName = contractName ?? structuredRequest?.ContractName,
                StructuredParseStatus = structuredParseStatus,
                PersonaId = request.PsycheRequest.PersonaId?.ToString(),
                PresetId = request.PsycheRequest.ProfileId?.ToString(),
                DirectiveIds = ToStringList(request.PsycheRequest.DirectiveIds),
                PatternIds = ToStringList(request.PsycheRequest.PatternIds),
                KnowledgeIds = ToStringList(request.PsycheRequest.KnowledgeIds),
                CaptureLevel = VKAIAuditCaptureLevel.Metadata,
                CreatedAt = _timeProvider.GetUtcNow()
            };

            var payload = new VKAIAuditPayload
            {
                PayloadRefId = _guidGenerator.Create(),
                AuditId = auditId,
                TenantId = tenantId,
                RequestPayload = request.PsycheRequest.UserInput,
                ResponsePayload = responseContent
            };

            await _auditSink.EnqueueAsync(record, payload, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Audit capture is best-effort and must never fail or disrupt a chat turn ([VST-01]).
        }
    }

    private static string ResolveAuditTenantId(VKChatTurnRequest request, VKChatArgs? chatArgs)
    {
        if (!string.IsNullOrWhiteSpace(request.TenantId))
        {
            return request.TenantId;
        }

        if (!string.IsNullOrWhiteSpace(chatArgs?.ScopeKey?.Value))
        {
            return chatArgs.ScopeKey.Value.Value;
        }

        return "default";
    }

    private static string[] ToStringList<T>(IReadOnlyList<T> items)
    {
        if (items.Count == 0)
        {
            return [];
        }

        var result = new string[items.Count];
        for (var i = 0; i < items.Count; i++)
        {
            result[i] = items[i]?.ToString() ?? string.Empty;
        }

        return result;
    }
}
