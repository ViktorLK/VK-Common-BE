#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.MEAI.Common.Diagnostics.Internal;
using VK.Blocks.AI.MEAI.Common.Shared;
using VK.Blocks.AI.MEAI.Governance.Internal;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.MEAI.Chat.Internal;

/// <summary>
/// A <see cref="FailoverChatClient"/> implementation that resolves candidate AI connections via <see cref="IVKAIRoutingPolicy"/>,
/// manages <see cref="IVKAICapacityLease"/> lifetimes, enforces cross-layer attempt caps, and reports invocation outcomes
/// to <see cref="IVKAIInvocationObserver"/>.
/// </summary>
// [ARCH-02] [AP.01] [CS.03] [CS.06] [MEA-07]
internal sealed class AIFailoverChatClient : FailoverChatClient
{
    private const string AffinityKeyProperty = "AffinityKey";
    private const string TurnIdProperty = "vk.turnId";
    private const string ScopeKeyProperty = "ScopeKey";
    private const string CorrelationTagsProperty = "CorrelationTags";
    private const string RoutingProfileProperty = "vk.routingProfile";
    private const string EstimatedTokensProperty = "vk.estimatedTokens";
    private const string EstimatedContextTokensProperty = "EstimatedContextTokens";
    private const string QuotaExceededErrorCode = "AISynapse.QuotaExceeded";
    private const string RateLimitExceededErrorCode = "AISynapse.RateLimitExceeded";
    private const string CapabilityMismatchErrorCode = "AISynapse.CapabilityMismatchOnDowngrade";
    private const string DefaultProfileName = "default";

    private readonly IChatClient _fallbackClient;
    private readonly IVKAIRoutingPolicy _routingPolicy;
    private readonly IVKAIInvocationObserver _invocationObserver;
    private readonly IVKGuidGenerator _guidGenerator;
    private readonly TimeProvider _timeProvider;
    private readonly Func<VKAIRouteCandidate, IChatClient?>? _candidateClientResolver;
    private readonly Func<VKAIRouteCandidate, VKAIScopeKey?, CancellationToken, ValueTask<(IChatClient Client, bool OwnsLifetime)?>>? _asyncCandidateClientResolver;
    private readonly IEnumerable<IVKMEAIProviderAdapter>? _providerAdapters;
    private readonly ResponseSchemaCache? _schemaCache;
    private readonly ILogger? _logger;
    private readonly int _maxTotalAttempts;
    private readonly Action? _onDispose;
    private readonly ConditionalWeakTable<RoutingContext, RequestRoutingState> _requestStates = new();

    public AIFailoverChatClient(
        IChatClient fallbackClient,
        IVKAIRoutingPolicy routingPolicy,
        IVKAIInvocationObserver invocationObserver,
        IVKGuidGenerator guidGenerator,
        TimeProvider? timeProvider = null,
        Func<VKAIRouteCandidate, IChatClient?>? candidateClientResolver = null,
        int maxTotalAttempts = 4,
        Action? onDispose = null,
        IEnumerable<IVKMEAIProviderAdapter>? providerAdapters = null,
        Func<VKAIRouteCandidate, VKAIScopeKey?, CancellationToken, ValueTask<(IChatClient Client, bool OwnsLifetime)?>>? asyncCandidateClientResolver = null,
        ResponseSchemaCache? schemaCache = null,
        ILogger? logger = null)
    {
        _fallbackClient = VKGuard.NotNull(fallbackClient);
        _routingPolicy = VKGuard.NotNull(routingPolicy);
        _invocationObserver = VKGuard.NotNull(invocationObserver);
        _guidGenerator = VKGuard.NotNull(guidGenerator);
        _timeProvider = timeProvider ?? TimeProvider.System;
        _candidateClientResolver = candidateClientResolver;
        _asyncCandidateClientResolver = asyncCandidateClientResolver;
        _providerAdapters = providerAdapters;
        _schemaCache = schemaCache;
        _logger = logger;
        _maxTotalAttempts = Math.Max(1, maxTotalAttempts);
        _onDispose = onDispose;
    }

    public override object? GetService(Type serviceType, object? serviceKey = null)
        => base.GetService(serviceType, serviceKey) ?? _fallbackClient.GetService(serviceType, serviceKey);

    protected override async ValueTask<IChatClient> SelectClientAsync(
        RoutingContext context,
        CancellationToken cancellationToken)
    {
        // [AP.01]
        VKGuard.NotNull(context);

        if (!_requestStates.TryGetValue(context, out RequestRoutingState? state))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await SelectInitialClientAsync(context, cancellationToken).ConfigureAwait(false);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            CleanupState(context, state);
            cancellationToken.ThrowIfCancellationRequested();
        }

        VKAIFailoverRequest? failoverRequest = state.PendingFailoverRequest;
        Exception? lastException = state.LastAttemptException;
        state.PendingFailoverRequest = null;
        state.LastAttemptException = null;

        if (failoverRequest is null)
        {
            CleanupState(context, state);
            throw new InvalidOperationException("No pending failover request was available for the next attempt.");
        }

        VKResult<VKAIRouteSelection> nextResult;
        try
        {
            nextResult = await _routingPolicy.SelectNextCandidateAsync(failoverRequest, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            CleanupState(context, state);
            throw;
        }

        if (nextResult.IsFailure)
        {
            CleanupState(context, state);
            if (IsControlPlaneRejection(nextResult.FirstError))
            {
                throw new AISecurityException(nextResult.FirstError, 1.0f);
            }

            if (lastException is not null)
            {
                ExceptionDispatchInfo.Capture(lastException).Throw();
            }

            throw new AISecurityException(nextResult.FirstError, 1.0f);
        }

        VKAIRouteSelection next = nextResult.Value;
        try
        {
            return await BindSelectionAsync(state, next, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            next.Dispose();
            CleanupState(context, state);
            throw;
        }
    }

    protected override async ValueTask OnRoutingUpdateAsync(
        RoutingContext context,
        FailoverChatClientAttempt attempt,
        bool isTerminal,
        CancellationToken cancellationToken)
    {
        // [AP.01]
        VKGuard.NotNull(context);
        VKGuard.NotNull(attempt);

        AttemptScopedChatClient? attemptClient = attempt.Client as AttemptScopedChatClient;
        AttemptScopedChatClient.AttemptTelemetry? telemetry = attemptClient?.Telemetry;

        if (!_requestStates.TryGetValue(context, out RequestRoutingState? state))
        {
            attemptClient?.Dispose();
            return;
        }

        VKAIRouteSelection? selection = state.CurrentSelection;
        state.CurrentSelection = null;

        string connectionId = selection?.Candidate.ConnectionId
            ?? context.ChatOptions?.ModelId
            ?? DefaultProfileName;
        string? reservationId = selection?.ReservationId;
        int attemptNo = selection?.AttemptNo ?? Math.Max(1, state.CurrentAttemptNo);

        // Dispose the per-attempt client immediately, but keep the capacity lease alive until
        // ReportOutcomeSafeAsync completes so InFlightAttemptRegistry marks it observed before release (SYN-01, SYN-07).
        attemptClient?.Dispose();

        try
        {
            string invocationId = _guidGenerator.Create().ToString("N");

            if (attempt.Exception is null)
            {
                UsageDetails? usage = telemetry?.Usage;
                (int? cachedTokens, int? reasoningTokens) = ExtractTokenDetails(usage);

                VKAIInvocationOutcome outcome = new()
                {
                    InvocationId = invocationId,
                    AttemptNo = attemptNo,
                    ConnectionId = connectionId,
                    IsSuccess = attempt.ResponseCompleted,
                    FailureKind = attempt.ResponseCompleted ? VKAIFailureKind.None : VKAIFailureKind.Cancelled,
                    FailureDisposition = VKAIFailureDisposition.None,
                    InputTokens = ToClampedInt(usage?.InputTokenCount),
                    OutputTokens = ToClampedInt(usage?.OutputTokenCount),
                    CachedTokens = cachedTokens,
                    ReasoningTokens = reasoningTokens,
                    CorrelationTags = state.OriginalRequest.CorrelationTags,
                    HasToolSideEffects = telemetry?.HasToolSideEffects ?? false,
                    Duration = attempt.Duration,
                    TimeToFirstToken = attempt.TimeToFirstUpdate,
                    ScopeKey = state.ScopeKey,
                    FirstChunkCommitted = attempt.OutputCommitted,
                    ReservationId = reservationId,
                    AffinityKey = state.OriginalRequest.AffinityKey
                };

                CancellationToken observerToken = attempt.ResponseCompleted ? cancellationToken : CancellationToken.None;
                await ReportOutcomeSafeAsync(outcome, observerToken).ConfigureAwait(false);
                CleanupState(context, state);
                return;
            }

            Exception exception = attempt.Exception;
            (VKAIFailureKind failureKind, int? httpStatusCode, TimeSpan? retryAfter, VKAIFailureDisposition disposition) =
                ClassifyFailure(exception, telemetry, attempt.OutputCommitted, cancellationToken, _timeProvider, _providerAdapters);

            UsageDetails? partialUsage = telemetry?.Usage;
            (int? partialCachedTokens, int? partialReasoningTokens) = ExtractTokenDetails(partialUsage);

            VKAIInvocationOutcome failureOutcome = new()
            {
                InvocationId = invocationId,
                AttemptNo = attemptNo,
                ConnectionId = connectionId,
                IsSuccess = false,
                FailureKind = failureKind,
                HttpStatusCode = httpStatusCode,
                RetryAfter = retryAfter,
                FailureDisposition = disposition,
                InputTokens = ToClampedInt(partialUsage?.InputTokenCount),
                OutputTokens = ToClampedInt(partialUsage?.OutputTokenCount),
                CachedTokens = partialCachedTokens,
                ReasoningTokens = partialReasoningTokens,
                CorrelationTags = state.OriginalRequest.CorrelationTags,
                HasToolSideEffects = telemetry?.HasToolSideEffects ?? false,
                Duration = attempt.Duration,
                TimeToFirstToken = attempt.TimeToFirstUpdate,
                ScopeKey = state.ScopeKey,
                FirstChunkCommitted = attempt.OutputCommitted,
                ReservationId = reservationId,
                AffinityKey = state.OriginalRequest.AffinityKey
            };

            CancellationToken failureObserverToken = cancellationToken.IsCancellationRequested
                ? CancellationToken.None
                : cancellationToken;
            await ReportOutcomeSafeAsync(failureOutcome, failureObserverToken).ConfigureAwait(false);

            if (isTerminal)
            {
                CleanupState(context, state);
                return;
            }

            if (state.IsDirectFallback ||
                state.SharedResilienceContext.HasExceededMaxTotalAttempts ||
                selection is null ||
                failureOutcome.FirstChunkCommitted ||
                failureOutcome.HasToolSideEffects ||
                failureOutcome.FailureDisposition is VKAIFailureDisposition.OutcomeUnknown or VKAIFailureDisposition.TerminalRejected ||
                exception is AISecurityException)
            {
                CleanupState(context, state);
                ExceptionDispatchInfo.Capture(exception).Throw();
            }

            state.PendingFailoverRequest = new VKAIFailoverRequest
            {
                OriginalRequest = state.OriginalRequest,
                Decision = selection.Decision,
                ExcludedConnectionIds = state.ExcludedConnectionIds,
                LastFailure = failureOutcome,
                NextAttemptNo = attemptNo + 1
            };
            state.LastAttemptException = exception;
        }
        finally
        {
            selection?.Dispose();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _fallbackClient.Dispose();
            _onDispose?.Invoke();
        }

        base.Dispose(disposing);
    }

    private async ValueTask<IChatClient> SelectInitialClientAsync(
        RoutingContext context,
        CancellationToken cancellationToken)
    {
        (VKAIRouteRequest routeRequest, VKAIScopeKey? scopeKey) = BuildRouteRequest(context.ChatOptions);
        VKResilienceContext sharedContext = VKResilienceContext.Create(
            operationKey: $"ai:chat:{routeRequest.Profile}",
            traceId: routeRequest.CorrelationTags?.TraceId ?? Activity.Current?.TraceId.ToString(),
            tenantId: scopeKey?.Value,
            operationName: "AIMEAI.Chat.Failover").WithMaxTotalAttempts(_maxTotalAttempts);

        RequestRoutingState state = new()
        {
            OriginalRequest = routeRequest,
            ScopeKey = scopeKey,
            SharedResilienceContext = sharedContext
        };
        _requestStates.AddOrUpdate(context, state);

        if (_routingPolicy.IsNoOp)
        {
            state.IsDirectFallback = true;
            state.CurrentAttemptNo = 1;
            string fallbackConnectionId = context.ChatOptions?.ModelId ?? DefaultProfileName;
            return CreateAttemptClient(_fallbackClient, state, fallbackConnectionId, candidateModelId: null);
        }

        VKResult<VKAIRouteSelection> selectionResult;
        try
        {
            selectionResult = await _routingPolicy.SelectCandidateAsync(routeRequest, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            CleanupState(context, state);
            throw;
        }

        if (selectionResult.IsFailure)
        {
            CleanupState(context, state);
            throw new AISecurityException(selectionResult.FirstError, 1.0f);
        }

        VKAIRouteSelection selection = selectionResult.Value;
        try
        {
            return await BindSelectionAsync(state, selection, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            selection.Dispose();
            CleanupState(context, state);
            throw;
        }
    }

    private async ValueTask<AttemptScopedChatClient> BindSelectionAsync(
        RequestRoutingState state,
        VKAIRouteSelection selection,
        CancellationToken cancellationToken)
    {
        state.IsDirectFallback = false;
        state.CurrentAttemptNo = selection.AttemptNo;
        state.ExcludedConnectionIds.Add(selection.Candidate.ConnectionId);

        IChatClient targetClient;
        bool ownsLifetime = false;

        if (_asyncCandidateClientResolver is not null)
        {
            (IChatClient Client, bool OwnsLifetime)? resolved = await _asyncCandidateClientResolver(
                selection.Candidate,
                state.ScopeKey,
                cancellationToken).ConfigureAwait(false);
            if (resolved is null)
            {
                throw new NotSupportedException(
                    $"Candidate connection '{selection.Candidate.ConnectionId}' could not be resolved to an IChatClient.");
            }

            targetClient = resolved.Value.Client;
            ownsLifetime = resolved.Value.OwnsLifetime;
        }
        else if (_candidateClientResolver is not null)
        {
            targetClient = _candidateClientResolver(selection.Candidate)
                ?? throw new NotSupportedException(
                    $"Candidate connection '{selection.Candidate.ConnectionId}' could not be resolved to an IChatClient.");
        }
        else
        {
            targetClient = _fallbackClient;
        }

        try
        {
            string? candidateModelId = ResolveCandidateModelId(selection.Candidate);
            VKAIProviderType? candidateProvider = Enum.TryParse<VKAIProviderType>(selection.Candidate.Provider, ignoreCase: true, out var parsedProvider)
                ? parsedProvider
                : null;
            AttemptScopedChatClient attemptClient = CreateAttemptClient(targetClient, state, selection.Candidate.ConnectionId, candidateModelId, candidateProvider, ownsLifetime);
            state.CurrentSelection = selection;
            return attemptClient;
        }
        catch
        {
            if (ownsLifetime)
            {
                targetClient.Dispose();
            }

            throw;
        }
    }

    private AttemptScopedChatClient CreateAttemptClient(
        IChatClient targetClient,
        RequestRoutingState state,
        string connectionId,
        string? candidateModelId,
        VKAIProviderType? candidateProvider = null,
        bool ownsInnerClient = false)
    {
        VKResilienceContext attemptContext = state.SharedResilienceContext.WithConnectionId(connectionId);
        attemptContext.RetryAfter = null;
        attemptContext.FirstChunkCommitted = false;
        return new AttemptScopedChatClient(targetClient, attemptContext, candidateModelId, _timeProvider, _providerAdapters, candidateProvider, _schemaCache, ownsInnerClient);
    }

    private void CleanupState(RoutingContext context, RequestRoutingState state)
    {
        state.CurrentSelection?.Dispose();
        state.CurrentSelection = null;
        state.PendingFailoverRequest = null;
        state.LastAttemptException = null;
        _requestStates.Remove(context);
    }

    private async ValueTask ReportOutcomeSafeAsync(VKAIInvocationOutcome outcome, CancellationToken cancellationToken)
    {
        try
        {
            await _invocationObserver.ReportAsync(outcome, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Observer failures must not alter invocation outcomes or mask provider exceptions.
            _logger?.InvocationObserverFailed(ex, outcome.ConnectionId, outcome.CorrelationTags?.TraceId ?? Activity.Current?.TraceId.ToString());
        }
    }

    private static string? ResolveCandidateModelId(VKAIRouteCandidate candidate)
        => !string.IsNullOrWhiteSpace(candidate.DeploymentName)
            ? candidate.DeploymentName
            : candidate.ModelId;

    private static (VKAIRouteRequest Request, VKAIScopeKey? ScopeKey) BuildRouteRequest(ChatOptions? options)
    {
        string? explicitAffinity = null;
        string? explicitProfile = null;
        string? turnId = null;
        VKAIScopeKey? scopeKey = null;
        VKAICorrelationTags? correlationTags = null;
        int? estimatedContextTokens = null;

        if (options?.AdditionalProperties is not null)
        {
            if (options.AdditionalProperties.TryGetValue(RoutingProfileProperty, out object? profileObj) &&
                profileObj is string profileStr &&
                !string.IsNullOrWhiteSpace(profileStr))
            {
                explicitProfile = profileStr;
            }

            if (options.AdditionalProperties.TryGetValue(AffinityKeyProperty, out object? affinityObj) &&
                affinityObj is string affinity &&
                !string.IsNullOrWhiteSpace(affinity))
            {
                explicitAffinity = affinity;
            }

            if (options.AdditionalProperties.TryGetValue(TurnIdProperty, out object? turnIdObj) &&
                turnIdObj is string turnIdStr &&
                !string.IsNullOrWhiteSpace(turnIdStr))
            {
                turnId = turnIdStr;
            }

            if (options.AdditionalProperties.TryGetValue(ScopeKeyProperty, out object? scopeObj) &&
                scopeObj is VKAIScopeKey scope)
            {
                scopeKey = scope;
            }

            if (options.AdditionalProperties.TryGetValue(CorrelationTagsProperty, out object? tagsObj) &&
                tagsObj is VKAICorrelationTags tags)
            {
                correlationTags = tags;
            }

            if (TryGetNonNegativeInt(options.AdditionalProperties, EstimatedTokensProperty, out int parsedTokens) ||
                TryGetNonNegativeInt(options.AdditionalProperties, EstimatedContextTokensProperty, out parsedTokens))
            {
                estimatedContextTokens = parsedTokens;
            }
        }

        if (options?.MaxOutputTokens is > 0 and int maxOutputTokens)
        {
            long totalEstimated = (long)(estimatedContextTokens ?? 0) + maxOutputTokens;
            estimatedContextTokens = totalEstimated > int.MaxValue ? int.MaxValue : (int)totalEstimated;
        }

        string? affinityKey = explicitAffinity
            ?? turnId
            ?? (!string.IsNullOrWhiteSpace(correlationTags?.RunId) ? correlationTags.RunId : null)
            ?? (!string.IsNullOrWhiteSpace(correlationTags?.SessionId) ? correlationTags.SessionId : null);

        VKAIRouteRequest request = new()
        {
            Profile = explicitProfile ?? (!string.IsNullOrWhiteSpace(options?.ModelId) ? options.ModelId : DefaultProfileName),
            RequiresTools = options?.Tools is { Count: > 0 },
            RequiresStructuredOutput = options?.ResponseFormat is ChatResponseFormatJson,
            EstimatedContextTokens = estimatedContextTokens,
            AffinityKey = affinityKey,
            ScopeKey = scopeKey,
            CorrelationTags = correlationTags
        };

        return (request, scopeKey);
    }

    // [AP.06] Never silently bypass quota, rate-limit, capability-mismatch, or security rejections.
    private static bool IsControlPlaneRejection(VKError error)
        => error.Type is VKErrorType.TooManyRequests
               or VKErrorType.Unauthorized
               or VKErrorType.Forbidden
               or VKErrorType.Validation
           || VKAIErrors.ExtractRetryAfter(error) is not null
           || error.Code.StartsWith("AI.Security.", StringComparison.Ordinal)
           || (error.Code.StartsWith("AISynapse.", StringComparison.Ordinal) &&
               !string.Equals(error.Code, "AISynapse.NoAvailableProvider", StringComparison.Ordinal));

    private static bool TryGetNonNegativeInt(
        AdditionalPropertiesDictionary properties,
        string key,
        out int value)
    {
        if (properties.TryGetValue(key, out object? raw) && raw is not null)
        {
            switch (raw)
            {
                case int i when i >= 0:
                    value = i;
                    return true;
                case long l when l >= 0:
                    value = l > int.MaxValue ? int.MaxValue : (int)l;
                    return true;
            }
        }

        value = 0;
        return false;
    }

    private static int? ToClampedInt(long? value)
        => value.HasValue ? (int)Math.Clamp(value.Value, int.MinValue, int.MaxValue) : null;

    private static (int? CachedTokens, int? ReasoningTokens) ExtractTokenDetails(UsageDetails? usage)
    {
        if (usage is null)
        {
            return (null, null);
        }

        int? cachedTokens = ToClampedInt(usage.CachedInputTokenCount)
            ?? TryGetAdditionalCount(usage.AdditionalCounts, "CachedInputTokenCount", "cached_tokens");

        int? reasoningTokens = ToClampedInt(usage.ReasoningTokenCount)
            ?? TryGetAdditionalCount(usage.AdditionalCounts, "ReasoningTokenCount", "reasoning_tokens", "OutputReasoningTokenCount");

        return (cachedTokens, reasoningTokens);
    }

    private static int? TryGetAdditionalCount(
        AdditionalPropertiesDictionary<long>? counts,
        params ReadOnlySpan<string> keys)
    {
        if (counts is null)
        {
            return null;
        }

        foreach (string key in keys)
        {
            if (counts.TryGetValue(key, out long value))
            {
                return (int)Math.Clamp(value, int.MinValue, int.MaxValue);
            }
        }

        return null;
    }

    private static (VKAIFailureKind FailureKind, int? HttpStatusCode, TimeSpan? RetryAfter, VKAIFailureDisposition Disposition) ClassifyFailure(
        Exception ex,
        AttemptScopedChatClient.AttemptTelemetry? telemetry,
        bool outputCommitted,
        CancellationToken callerToken,
        TimeProvider timeProvider,
        IEnumerable<IVKMEAIProviderAdapter>? providerAdapters)
    {
        int? httpStatusCode = telemetry?.HttpStatusCode ?? ExtractHttpStatusCode(ex, providerAdapters);
        TimeSpan? retryAfter = telemetry?.RetryAfter ?? AIMEAIRetryAfterHelper.Extract(ex, timeProvider, providerAdapters);
        VKAIFailureDisposition disposition = telemetry?.FailureDisposition ?? VKAIFailureDisposition.None;

        if (ex is OperationCanceledException && callerToken.IsCancellationRequested)
        {
            return (VKAIFailureKind.Cancelled, httpStatusCode, retryAfter, VKAIFailureDisposition.None);
        }

        if (outputCommitted)
        {
            return (VKAIFailureKind.StreamInterrupted, httpStatusCode, retryAfter, VKAIFailureDisposition.OutcomeUnknown);
        }

        VKError? adapterError = TryMapViaAdapters(ex, timeProvider, providerAdapters);

        if (ex is TimeoutException ||
            (ex is OperationCanceledException && !callerToken.IsCancellationRequested) ||
            (adapterError is not null && string.Equals(adapterError.Code, VKAIErrors.Timeout.Code, StringComparison.Ordinal)))
        {
            return (VKAIFailureKind.Timeout, httpStatusCode, retryAfter, VKAIFailureDisposition.OutcomeUnknown);
        }

        if (ex is AISecurityException)
        {
            return (VKAIFailureKind.ContentRejected, httpStatusCode, retryAfter, VKAIFailureDisposition.TerminalRejected);
        }

        if (httpStatusCode.HasValue)
        {
            VKAIFailureKind byStatus = httpStatusCode.Value switch
            {
                (int)HttpStatusCode.TooManyRequests => VKAIFailureKind.RateLimited,
                (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden => VKAIFailureKind.AuthFailed,
                (int)HttpStatusCode.RequestTimeout => VKAIFailureKind.Timeout,
                >= 400 and < 500 => VKAIFailureKind.BadRequest,
                >= (int)HttpStatusCode.InternalServerError => VKAIFailureKind.ServerError,
                _ => VKAIFailureKind.Transport
            };

            if (disposition == VKAIFailureDisposition.None)
            {
                disposition = httpStatusCode.Value switch
                {
                    (int)HttpStatusCode.TooManyRequests
                        or (int)HttpStatusCode.Unauthorized
                        or (int)HttpStatusCode.Forbidden
                        or (int)HttpStatusCode.ServiceUnavailable
                        or (int)HttpStatusCode.BadGateway => VKAIFailureDisposition.RequestNotAccepted,
                    (int)HttpStatusCode.RequestTimeout
                        or (int)HttpStatusCode.GatewayTimeout => VKAIFailureDisposition.OutcomeUnknown,
                    >= 400 and < 500 => VKAIFailureDisposition.TerminalRejected,
                    _ => VKAIFailureDisposition.None
                };
            }

            return (byStatus, httpStatusCode, retryAfter, disposition);
        }

        if (adapterError is not null)
        {
            if (adapterError.Type == VKErrorType.Validation)
            {
                return (VKAIFailureKind.BadRequest, (int)HttpStatusCode.BadRequest, retryAfter, VKAIFailureDisposition.TerminalRejected);
            }

            if (adapterError.Type == VKErrorType.Unauthorized)
            {
                return (VKAIFailureKind.AuthFailed, (int)HttpStatusCode.Unauthorized, retryAfter, VKAIFailureDisposition.RequestNotAccepted);
            }

            if (adapterError.Type == VKErrorType.TooManyRequests)
            {
                return (VKAIFailureKind.RateLimited, (int)HttpStatusCode.TooManyRequests, retryAfter, VKAIFailureDisposition.RequestNotAccepted);
            }
        }

        if (ex is HttpRequestException httpEx)
        {
            if (disposition == VKAIFailureDisposition.None)
            {
                disposition = httpEx.HttpRequestError switch
                {
                    HttpRequestError.NameResolutionError
                        or HttpRequestError.ConnectionError
                        or HttpRequestError.SecureConnectionError
                        or HttpRequestError.ProxyTunnelError => VKAIFailureDisposition.RequestNotAccepted,
                    _ => VKAIFailureDisposition.OutcomeUnknown
                };
            }

            return (VKAIFailureKind.Transport, null, retryAfter, disposition);
        }

        return (VKAIFailureKind.ServerError, null, retryAfter, disposition);
    }

    private static VKError? TryMapViaAdapters(
        Exception ex,
        TimeProvider timeProvider,
        IEnumerable<IVKMEAIProviderAdapter>? providerAdapters)
    {
        if (providerAdapters is null)
        {
            return null;
        }

        foreach (IVKMEAIProviderAdapter adapter in providerAdapters)
        {
            VKError? mapped = adapter.TryMapException(ex, timeProvider);
            if (mapped is not null)
            {
                return mapped;
            }
        }

        return null;
    }

    private static int? ExtractHttpStatusCode(
        Exception ex,
        IEnumerable<IVKMEAIProviderAdapter>? providerAdapters)
    {
        if (providerAdapters is not null)
        {
            foreach (IVKMEAIProviderAdapter adapter in providerAdapters)
            {
                int? statusCode = adapter.TryExtractHttpStatusCode(ex);
                if (statusCode is > 0)
                {
                    return statusCode.Value;
                }
            }
        }

        return ex is HttpRequestException httpEx && httpEx.StatusCode.HasValue
            ? (int)httpEx.StatusCode.Value
            : null;
    }

    private sealed class RequestRoutingState
    {
        public required VKAIRouteRequest OriginalRequest { get; init; }
        public required VKAIScopeKey? ScopeKey { get; init; }
        public required VKResilienceContext SharedResilienceContext { get; init; }
        public HashSet<string> ExcludedConnectionIds { get; } = new(StringComparer.OrdinalIgnoreCase);
        public VKAIRouteSelection? CurrentSelection { get; set; }
        public VKAIFailoverRequest? PendingFailoverRequest { get; set; }
        public Exception? LastAttemptException { get; set; }
        public bool IsDirectFallback { get; set; }
        public int CurrentAttemptNo { get; set; }
    }
}
