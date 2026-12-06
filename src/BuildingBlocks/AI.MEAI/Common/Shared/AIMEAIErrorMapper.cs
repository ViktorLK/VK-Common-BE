using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using VK.Blocks.AI.MEAI.Governance.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Common.Shared;

/// <summary>
/// Maps MEAI, provider-adapter, and HTTP exceptions to VK structured errors.
/// Adheres to CS.01: Typed Result and named error constants.
/// </summary>
internal static class AIMEAIErrorMapper
{
    public static VKError Map(Exception exception)
        => Map(exception, TimeProvider.System, providerAdapters: null);

    public static VKError Map(Exception exception, TimeProvider timeProvider)
        => Map(exception, timeProvider, providerAdapters: null);

    public static VKError Map(
        Exception exception,
        TimeProvider timeProvider,
        IEnumerable<IVKMEAIProviderAdapter>? providerAdapters)
    {
        // [AP.01] [CS.01]
        VKGuard.NotNull(exception);
        VKGuard.NotNull(timeProvider);

        if (exception is AISecurityException secEx)
        {
            return secEx.Error;
        }

        if (providerAdapters is not null)
        {
            foreach (IVKMEAIProviderAdapter adapter in providerAdapters)
            {
                VKError? mapped = adapter.TryMapException(exception, timeProvider);
                if (mapped is not null)
                {
                    return mapped;
                }
            }

            foreach (IVKMEAIProviderAdapter adapter in providerAdapters)
            {
                int? statusCode = adapter.TryExtractHttpStatusCode(exception);
                if (statusCode is > 0)
                {
                    return MapHttpStatusCode(
                        statusCode.Value,
                        exception,
                        timeProvider,
                        defaultFallback: VKAIErrors.ProviderError,
                        providerAdapters);
                }
            }
        }

        return exception switch
        {
            HttpRequestException httpEx => httpEx.StatusCode is { } statusCode
                ? MapHttpStatusCode((int)statusCode, httpEx, timeProvider, defaultFallback: VKAIErrors.ServiceUnavailable, providerAdapters)
                : VKAIErrors.ServiceUnavailable,
            OperationCanceledException or TimeoutException => VKAIErrors.Timeout,
            _ => VKAIErrorMapper.Map(exception)
        };
    }

    public static VKResult<T> MapToResult<T>(
        Exception exception,
        IEnumerable<IVKMEAIProviderAdapter>? providerAdapters = null)
        => MapToResult<T>(exception, TimeProvider.System, providerAdapters);

    public static VKResult<T> MapToResult<T>(
        Exception exception,
        TimeProvider timeProvider,
        IEnumerable<IVKMEAIProviderAdapter>? providerAdapters = null)
    {
        VKError error = Map(exception, timeProvider, providerAdapters);
        return VKResult.Failure<T>(error);
    }

    private static VKError MapHttpStatusCode(
        int statusCode,
        Exception exception,
        TimeProvider timeProvider,
        VKError defaultFallback,
        IEnumerable<IVKMEAIProviderAdapter>? providerAdapters)
    {
        return statusCode switch
        {
            (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden => VKAIErrors.AuthenticationFailed,
            (int)HttpStatusCode.TooManyRequests => VKAIErrors.RateLimited(AIMEAIRetryAfterHelper.Extract(exception, timeProvider, providerAdapters)),
            (int)HttpStatusCode.RequestTimeout => VKAIErrors.Timeout,
            (int)HttpStatusCode.NotFound => VKAIErrors.InvalidModel,
            (int)HttpStatusCode.BadRequest => VKAIErrors.InvalidRequest("The AI provider rejected the request as invalid."),
            (int)HttpStatusCode.GatewayTimeout => VKAIErrors.OutcomeUnknown,
            >= (int)HttpStatusCode.InternalServerError => VKAIErrors.ServiceUnavailable,
            _ => defaultFallback
        };
    }
}
