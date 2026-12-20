using Microsoft.Extensions.Logging;
using System;
using VK.Blocks.Core;

namespace VK.Blocks.ExceptionHandling.Common.Diagnostics.Internal;

/// <summary>
/// Diagnostics for the ExceptionHandling building block.
/// This will auto-generate ActivitySource and Meter using [VKBlockDiagnostics] source generator.
/// </summary>
[VKBlockDiagnostics<VKExceptionHandlingBlock>]
internal static partial class ExceptionHandlingDiagnostics
{

    // --- Merged from ExceptionHandlingLog ---
    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "An unhandled exception occurred: {Message}. TraceId: {TraceId}")]
    public static partial void UnhandledException(this ILogger logger, Exception exception, string message, string? traceId);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Exception successfully handled by {Handler}. TraceId: {TraceId}")]
    public static partial void ExceptionHandled(this ILogger logger, string handler, string? traceId);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Exception pipeline could not find a suitable handler for {ExceptionType}. TraceId: {TraceId}")]
    public static partial void NoHandlerFound(this ILogger logger, Exception exception, string exceptionType, string? traceId);
}
