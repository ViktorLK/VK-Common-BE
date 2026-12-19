using System;
using System.Diagnostics;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Diagnostics.Internal;

namespace VK.Blocks.Resilience.Http.Internal;

// [AP.01] sealed
internal sealed class ResilienceDelegatingHandler : DelegatingHandler
{
    private readonly string _pipelineName;
    private readonly IServiceProvider _serviceProvider;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ResilienceDelegatingHandler> _logger;

    public ResilienceDelegatingHandler(string pipelineName, IServiceProvider serviceProvider)
    {
        _pipelineName = VKGuard.NotNullOrWhiteSpace(pipelineName);
        _serviceProvider = VKGuard.NotNull(serviceProvider);
        // [CS.07] Optional TimeProvider and ILogger fallbacks when minimal DI containers omit Core/Logging.
        _timeProvider = serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System;
        _logger = serviceProvider.GetService<ILogger<ResilienceDelegatingHandler>>() ?? NullLogger<ResilienceDelegatingHandler>.Instance;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        VKGuard.NotNull(request);

        var registry = _serviceProvider.GetRequiredService<IVKPolicyRegistry>();
        var pipeline = registry.GetPipeline(_pipelineName);

        var context = VKResilienceContext.Create(
            operationKey: $"http:{request.Method}:{request.RequestUri?.Host ?? "unknown"}",
            traceId: Activity.Current?.TraceId.ToString(),
            operationName: "HttpClient.SendAsync");

        HttpResponseMessage? lastFailedResponse = null;
        VKResult<HttpResponseMessage> result;

        try
        {
            result = await pipeline.ExecuteAsync<HttpResponseMessage>(
                async (ctx, ct) =>
                {
                    lastFailedResponse?.Dispose();
                    lastFailedResponse = null;

                    var response = await base.SendAsync(request, ct).ConfigureAwait(false);
                    int statusCode = (int)response.StatusCode;

                    if (statusCode == 408 || statusCode == 429 || statusCode >= 500)
                    {
                        PopulateRetryAfter(response, ctx);
                        lastFailedResponse = response;

                        VKErrorType errorType = statusCode switch
                        {
                            408 => VKErrorType.Timeout,
                            429 => VKErrorType.TooManyRequests,
                            _ => VKErrorType.ServiceUnavailable
                        };

                        return VKResult.Failure<HttpResponseMessage>(
                            new VKError($"Http.{statusCode}", $"HTTP request failed with status code {response.StatusCode}", errorType));
                    }

                    return VKResult.Success(response);
                },
                context: context,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            lastFailedResponse?.Dispose();
            throw;
        }

        if (result.IsSuccess)
        {
            lastFailedResponse?.Dispose();
            return result.Value!;
        }

        lastFailedResponse?.Dispose();
        _logger.LogPipelineFailed(_pipelineName, context.OperationKey, result.FirstError.Code, context.TraceId);

        // If resilience attempts were exhausted with an error, throw an HttpRequestException
        throw new HttpRequestException($"Resilience pipeline '{_pipelineName}' failed: {result.FirstError.Description}");
    }

    private void PopulateRetryAfter(HttpResponseMessage response, VKResilienceContext context)
    {
        if (response.Headers.RetryAfter is not { } retryAfterHeader)
        {
            return;
        }

        if (retryAfterHeader.Delta is { } delta && delta > TimeSpan.Zero)
        {
            context.RetryAfter = delta;
        }
        else if (retryAfterHeader.Date is { } retryDate)
        {
            TimeSpan remaining = retryDate - _timeProvider.GetUtcNow();
            if (remaining > TimeSpan.Zero)
            {
                context.RetryAfter = remaining;
            }
        }
    }
}
