using System;
using System.Net.Http.Headers;

namespace VK.Blocks.AI.MEAI.Google.Common.Shared;

internal sealed class GoogleEmbeddingHttpException : Exception
{
    public GoogleEmbeddingHttpException(
        int statusCode,
        RetryConditionHeaderValue? retryAfterHeader,
        string? retryAfterMsHeader,
        string responseBody)
        : base($"Google Gemini embedding request failed with HTTP {statusCode}: {responseBody}")
    {
        StatusCode = statusCode;
        RetryAfterHeader = retryAfterHeader;
        RetryAfterMsHeader = retryAfterMsHeader;
        ResponseBody = responseBody ?? string.Empty;
    }

    public int StatusCode { get; }

    public RetryConditionHeaderValue? RetryAfterHeader { get; }

    public string? RetryAfterMsHeader { get; }

    public string ResponseBody { get; }
}
