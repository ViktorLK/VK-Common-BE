using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.MEAI.Common.Shared;

/// <summary>
/// DelegatingHandler applying <c>VK.Blocks.Resilience</c> transport-level retry and per-attempt timeout
/// using the shared <c>ai.model-call</c> policy without circuit-breaker state (OWN-TRANSPORT-RESILIENCE, MEA-06).
/// </summary>
// [AP.01] [OR.03] [CS.03] [CS.06]
internal sealed class AIMEAITransportResilienceHandler : DelegatingHandler
{
    private const string Http502ErrorCode = "Http.502";
    private const string Http503ErrorCode = "Http.503";
    private const string HttpTransientErrorCode = "Http.Transient";
    private const string HttpOutcomeUnknownErrorCode = "Http.OutcomeUnknown";
    private const long MaxRetryableRequestBodyBytes = 16 * 1024 * 1024;

    private readonly string _clientName;
    private readonly IServiceProvider _serviceProvider;
    private readonly VKAIProviderType? _provider;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIMEAITransportResilienceHandler"/> class.
    /// </summary>
    /// <param name="clientName">The named HttpClient identifier used for operation diagnostics.</param>
    /// <param name="serviceProvider">The service provider used to resolve <see cref="IVKPolicyRegistry"/> and options.</param>
    /// <param name="provider">Optional provider type associated with the named HttpClient.</param>
    public AIMEAITransportResilienceHandler(
        string clientName,
        IServiceProvider serviceProvider,
        VKAIProviderType? provider = null)
    {
        _clientName = VKGuard.NotNullOrWhiteSpace(clientName);
        _serviceProvider = VKGuard.NotNull(serviceProvider);
        _provider = provider;
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        // [AP.01]
        VKGuard.NotNull(request);

        VKAIMEAITransportResilienceOptions transportOptions =
            _serviceProvider.GetService<VKAIMEAIOptions>()?.TransportResilience
            ?? new VKAIMEAITransportResilienceOptions();

        VKAIOptions? aiOptions = _serviceProvider.GetService<VKAIOptions>();
        bool allowNoOp = transportOptions.AllowNoOpResilience || (aiOptions?.AllowNoOpResilience == true);

        // [CS.07] Fail fast unless AllowNoOpResilience is explicitly opted in.
        IVKPolicyRegistry? registry = _serviceProvider.GetService<IVKPolicyRegistry>();
        if (registry is null)
        {
            if (!allowNoOp)
            {
                throw new InvalidOperationException(
                    "IVKPolicyRegistry is required for AI.MEAI outbound transport resilience. Register VK.Blocks.Resilience or set AllowNoOpResilience = true.");
            }

            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        TimeProvider timeProvider = _serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System;
        string basePipelineName = string.IsNullOrWhiteSpace(transportOptions.PipelineName)
            ? VKAIConstants.AIModelCallPipelineName
            : transportOptions.PipelineName;
        string pipelineName = string.Equals(basePipelineName, VKAIConstants.AIModelCallPipelineName, StringComparison.Ordinal)
            ? VKAIMEAIDiagnosticsConstants.GetTransportPipelineName(_clientName)
            : $"{basePipelineName}:{_clientName}";

        TimeSpan attemptTimeout = _provider.HasValue &&
            transportOptions.ProviderAttemptTimeouts.TryGetValue(_provider.Value, out TimeSpan providerTimeout) &&
            providerTimeout > TimeSpan.Zero
                ? providerTimeout
                : transportOptions.AttemptTimeout;

        // [OR.03] [MEA-06] Transport resilience owns per-attempt timeout and bounded transient retry only;
        // circuit state (OWN-CONN-HEALTH) and 429/401/long-Retry-After routing decisions belong to AI.Synapse / AIFailoverChatClient.
        IVKResiliencePipeline pipeline = registry.GetOrAddPipeline(
            pipelineName,
            builder => builder
                .AddRetry(
                    backoffType: VKRetryBackoffType.Exponential,
                    maxRetries: transportOptions.MaxRetries,
                    initialDelay: transportOptions.InitialRetryDelay,
                    backoffMultiplier: transportOptions.BackoffMultiplier,
                    useJitter: true,
                    maxDelay: transportOptions.MaxRetryDelay,
                    shouldRetry: ShouldRetryTransportError)
                .AddAttemptTimeout(attemptTimeout)
                .Build());

        MEAIResilienceContextScope? scope = MEAIResilienceContextScope.Current;
        VKResilienceContext context = scope?.ResilienceContext ?? VKResilienceContext.Create(
            operationKey: $"http:{_clientName}:{request.Method}:{request.RequestUri?.Host ?? "unknown"}",
            traceId: Activity.Current?.TraceId.ToString(),
            operationName: "AIMEAI.HttpClient.SendAsync").WithMaxTotalAttempts(transportOptions.MaxTotalAttempts);

        if (context.HasExceededMaxTotalAttempts)
        {
            scope?.RecordHttpFailure(statusCode: null, retryAfter: null, VKAIFailureDisposition.RequestNotAccepted);
            throw new HttpRequestException(
                $"Transport resilience attempt cap ({context.MaxTotalAttempts}) exceeded before sending request on pipeline '{pipelineName}'.");
        }

        byte[]? bufferedBody = null;
        bool canCloneForRetry = transportOptions.MaxRetries > 0 && context.IsIdempotent;
        if (canCloneForRetry && request.Content is not null)
        {
            long? contentLength = request.Content.Headers.ContentLength;
            if (!contentLength.HasValue || contentLength.Value > MaxRetryableRequestBodyBytes)
            {
                // Avoid consuming non-seekable streams with unknown length or payloads exceeding the buffer cap.
                canCloneForRetry = false;
            }
            else
            {
                try
                {
                    bufferedBody = await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                    if (bufferedBody.LongLength > MaxRetryableRequestBodyBytes)
                    {
                        bufferedBody = null;
                        canCloneForRetry = false;
                    }
                }
                catch (HttpRequestException)
                {
                    bufferedBody = null;
                    canCloneForRetry = false;
                }
            }
        }

        if (!canCloneForRetry)
        {
            context = context.WithIdempotent(false);
        }

        HttpResponseMessage? lastServerErrorResponse = null;
        Exception? lastTransientException = null;

        VKResult<HttpResponseMessage> result;
        try
        {
            result = await pipeline.ExecuteAsync<HttpResponseMessage>(
                async (ctx, ct) =>
                {
                    lastServerErrorResponse?.Dispose();
                    lastServerErrorResponse = null;
                    lastTransientException = null;
                    scope?.ResetAttemptDiagnostics();

                    HttpRequestMessage? clonedRequest = canCloneForRetry ? CloneRequest(request, bufferedBody) : null;
                    HttpRequestMessage attemptRequest = clonedRequest ?? request;

                    try
                    {
                        HttpResponseMessage response = await base.SendAsync(attemptRequest, ct).ConfigureAwait(false);
                        int statusCode = (int)response.StatusCode;

                        if (response.StatusCode == HttpStatusCode.TooManyRequests)
                        {
                            TimeSpan? retryAfter = AIMEAIRetryAfterHelper.Extract(response.Headers, timeProvider);
                            if (retryAfter.HasValue)
                            {
                                ctx.RetryAfter = retryAfter;
                            }

                            scope?.RecordHttpFailure(statusCode, retryAfter, VKAIFailureDisposition.RequestNotAccepted);
                            return VKResult.Success(response);
                        }

                        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                        {
                            scope?.RecordHttpFailure(statusCode, retryAfter: null, VKAIFailureDisposition.RequestNotAccepted);
                            return VKResult.Success(response);
                        }

                        if (response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout)
                        {
                            scope?.RecordHttpFailure(statusCode, retryAfter: null, VKAIFailureDisposition.OutcomeUnknown);
                            return VKResult.Success(response);
                        }

                        if (statusCode is >= 400 and < 500)
                        {
                            scope?.RecordHttpFailure(statusCode, retryAfter: null, VKAIFailureDisposition.TerminalRejected);
                            return VKResult.Success(response);
                        }

                        if (statusCode >= 500)
                        {
                            TimeSpan? retryAfter = AIMEAIRetryAfterHelper.Extract(response.Headers, timeProvider);
                            bool isRetryableTransport5xx = response.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable;
                            if (!isRetryableTransport5xx)
                            {
                                VKAIFailureDisposition nonRetryDisposition = response.StatusCode is HttpStatusCode.NotImplemented or HttpStatusCode.HttpVersionNotSupported
                                    ? VKAIFailureDisposition.TerminalRejected
                                    : VKAIFailureDisposition.None;
                                scope?.RecordHttpFailure(statusCode, retryAfter, nonRetryDisposition);
                                return VKResult.Success(response);
                            }

                            if (retryAfter.HasValue && retryAfter.Value > transportOptions.MaxRetryDelay)
                            {
                                // Do not stall transport retries on long Retry-After hints; surface immediately to failover.
                                scope?.RecordHttpFailure(statusCode, retryAfter, VKAIFailureDisposition.RequestNotAccepted);
                                return VKResult.Success(response);
                            }

                            if (retryAfter.HasValue)
                            {
                                ctx.RetryAfter = retryAfter;
                            }

                            scope?.RecordHttpFailure(statusCode, retryAfter, VKAIFailureDisposition.RequestNotAccepted);
                            lastServerErrorResponse = response;
                            return VKResult.Failure<HttpResponseMessage>(CreateHttpServerError(statusCode));
                        }

                        return VKResult.Success(response);
                    }
                    catch (HttpRequestException ex) when (!cancellationToken.IsCancellationRequested)
                    {
                        VKAIFailureDisposition disposition = ClassifyHttpRequestExceptionDisposition(ex);
                        scope?.RecordHttpFailure((int?)ex.StatusCode, retryAfter: null, disposition);
                        lastTransientException = ex;
                        return VKResult.Failure<HttpResponseMessage>(
                            disposition == VKAIFailureDisposition.OutcomeUnknown
                                ? CreateOutcomeUnknownError(ex.Message)
                                : CreateTransientError(ex.Message));
                    }
                    catch (TimeoutException ex) when (!cancellationToken.IsCancellationRequested)
                    {
                        scope?.RecordHttpFailure(statusCode: null, retryAfter: null, VKAIFailureDisposition.OutcomeUnknown);
                        lastTransientException = ex;
                        return VKResult.Failure<HttpResponseMessage>(
                            CreateOutcomeUnknownError(ex.Message));
                    }
                    catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested && !ct.IsCancellationRequested)
                    {
                        scope?.RecordHttpFailure(statusCode: null, retryAfter: null, VKAIFailureDisposition.OutcomeUnknown);
                        lastTransientException = ex.InnerException is TimeoutException timeoutEx ? timeoutEx : ex;
                        return VKResult.Failure<HttpResponseMessage>(
                            CreateOutcomeUnknownError(lastTransientException.Message));
                    }
                    finally
                    {
                        clonedRequest?.Dispose();
                    }
                },
                context: context,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            lastServerErrorResponse?.Dispose();
            throw;
        }

        if (result.IsSuccess)
        {
            lastServerErrorResponse?.Dispose();
            return result.Value;
        }

        if (result.FirstError.Code == VKResilienceErrors.Timeout.Code)
        {
            lastServerErrorResponse?.Dispose();
            scope?.RecordHttpFailure(statusCode: null, retryAfter: null, VKAIFailureDisposition.OutcomeUnknown);
            throw new TimeoutException(result.FirstError.Description);
        }

        if (lastServerErrorResponse is not null)
        {
            return lastServerErrorResponse;
        }

        if (lastTransientException is not null)
        {
            ExceptionDispatchInfo.Capture(lastTransientException).Throw();
        }

        throw new HttpRequestException($"Transport resilience pipeline '{pipelineName}' failed: {result.FirstError.Description}");
    }

    private static VKError CreateHttpServerError(int statusCode)
        => new($"Http.{statusCode}", $"HTTP server error {statusCode}");

    private static VKError CreateTransientError(string message)
        => new(HttpTransientErrorCode, message);

    private static VKError CreateOutcomeUnknownError(string message)
        => new(HttpOutcomeUnknownErrorCode, message);

    private static bool ShouldRetryTransportError(VKError error) =>
        string.Equals(error.Code, Http502ErrorCode, StringComparison.Ordinal) ||
        string.Equals(error.Code, Http503ErrorCode, StringComparison.Ordinal) ||
        string.Equals(error.Code, HttpTransientErrorCode, StringComparison.Ordinal);

    private static HttpRequestMessage CloneRequest(HttpRequestMessage source, byte[]? bufferedBody)
    {
        HttpRequestMessage clone = new(source.Method, source.RequestUri)
        {
            Version = source.Version,
            VersionPolicy = source.VersionPolicy
        };

        foreach (var header in source.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        foreach (var option in source.Options)
        {
            clone.Options.Set(new HttpRequestOptionsKey<object?>(option.Key), option.Value);
        }

        if (bufferedBody is not null)
        {
            ByteArrayContent content = new(bufferedBody);
            if (source.Content is not null)
            {
                foreach (var header in source.Content.Headers)
                {
                    content.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            clone.Content = content;
        }

        return clone;
    }

    private static VKAIFailureDisposition ClassifyHttpRequestExceptionDisposition(HttpRequestException exception) =>
        exception.HttpRequestError switch
        {
            HttpRequestError.NameResolutionError
                or HttpRequestError.ConnectionError
                or HttpRequestError.SecureConnectionError
                or HttpRequestError.ProxyTunnelError => VKAIFailureDisposition.RequestNotAccepted,
            _ => VKAIFailureDisposition.OutcomeUnknown
        };
}
