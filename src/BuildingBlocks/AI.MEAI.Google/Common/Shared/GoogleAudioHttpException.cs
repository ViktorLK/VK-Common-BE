using System;
using System.Net.Http.Headers;

namespace VK.Blocks.AI.MEAI.Google.Common.Shared;

internal sealed class GoogleAudioHttpException : Exception
{
    public GoogleAudioHttpException(
        string operation,
        int statusCode,
        RetryConditionHeaderValue? retryAfterHeader,
        string? retryAfterMsHeader,
        string responseBody)
        : base($"Google Gemini {operation} request failed with HTTP {statusCode}: {responseBody}")
    {
        Operation = operation;
        StatusCode = statusCode;
        RetryAfterHeader = retryAfterHeader;
        RetryAfterMsHeader = retryAfterMsHeader;
        ResponseBody = responseBody ?? string.Empty;
    }

    public string Operation { get; }

    public int StatusCode { get; }

    public RetryConditionHeaderValue? RetryAfterHeader { get; }

    public string? RetryAfterMsHeader { get; }

    public string ResponseBody { get; }
}
