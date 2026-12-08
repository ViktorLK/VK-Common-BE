using System;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Common.Diagnostics.Internal;

// [SG Diagnostics]
[VKBlockDiagnostics<VKAIMEAIBlock>]
internal static partial class AIMEAIDiagnostics
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "AI Chat response completed in {DurationMs}ms. Model: {Model}. PromptTokens: {PromptTokens}, CompletionTokens: {CompletionTokens}. TraceId: {TraceId}")]
    public static partial void ChatCompleted(this ILogger logger, double durationMs, string? model, long promptTokens, long completionTokens, string? traceId);

    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "AI Chat request failed after {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void ChatFailed(this ILogger logger, Exception ex, double durationMs, string? traceId);

    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "AI Chat streaming completed in {DurationMs}ms. PromptTokens: {PromptTokens}, CompletionTokens: {CompletionTokens}. TraceId: {TraceId}")]
    public static partial void StreamingCompleted(this ILogger logger, double durationMs, long promptTokens, long completionTokens, string? traceId);

    [LoggerMessage(EventId = 4, Level = LogLevel.Error, Message = "AI Chat streaming initialization failed. TraceId: {TraceId}")]
    public static partial void StreamingInitFailed(this ILogger logger, Exception ex, string? traceId);

    [LoggerMessage(EventId = 5, Level = LogLevel.Warning, Message = "Prompt injection attempt detected. Type: {PatternType}, Confidence: {ConfidenceScore}. TraceId: {TraceId}")]
    public static partial void PromptInjectionDetected(this ILogger logger, string patternType, float confidenceScore, string? traceId);

    [LoggerMessage(EventId = 6, Level = LogLevel.Warning, Message = "Token request cap exceeded. EstimatedTokens: {EstimatedTokens}, MaxContextTokens: {MaxContextTokens}. TraceId: {TraceId}")]
    public static partial void TokenRequestCapExceeded(this ILogger logger, int estimatedTokens, int maxContextTokens, string? traceId);

    [LoggerMessage(EventId = 7, Level = LogLevel.Information, Message = "AI Embedding generation completed in {DurationMs}ms. Count: {ItemCount}, VectorDimensions: {Dimensions}. TraceId: {TraceId}")]
    public static partial void EmbeddingCompleted(this ILogger logger, double durationMs, int itemCount, int dimensions, string? traceId);

    [LoggerMessage(EventId = 8, Level = LogLevel.Error, Message = "AI Embedding generation failed after {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void EmbeddingFailed(this ILogger logger, Exception ex, double durationMs, string? traceId);

    [LoggerMessage(EventId = 9, Level = LogLevel.Error, Message = "AI Speech streaming failed. TraceId: {TraceId}")]
    public static partial void SpeechStreamingFailed(this ILogger logger, Exception ex, string? traceId);

    [LoggerMessage(EventId = 10, Level = LogLevel.Information, Message = "AI Speech synthesis completed in {DurationMs}ms. Model: {Model}. TraceId: {TraceId}")]
    public static partial void SpeechCompleted(this ILogger logger, double durationMs, string? model, string? traceId);

    [LoggerMessage(EventId = 11, Level = LogLevel.Error, Message = "AI Speech synthesis failed after {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void SpeechFailed(this ILogger logger, Exception ex, double durationMs, string? traceId);

    [LoggerMessage(EventId = 12, Level = LogLevel.Information, Message = "AI Audio transcription completed in {DurationMs}ms. Model: {Model}. TraceId: {TraceId}")]
    public static partial void TranscriptionCompleted(this ILogger logger, double durationMs, string? model, string? traceId);

    [LoggerMessage(EventId = 13, Level = LogLevel.Error, Message = "AI Audio transcription failed after {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void TranscriptionFailed(this ILogger logger, Exception ex, double durationMs, string? traceId);

    [LoggerMessage(EventId = 14, Level = LogLevel.Information, Message = "AI Image generation completed in {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void ImageGenerationCompleted(this ILogger logger, double durationMs, string? traceId);

    [LoggerMessage(EventId = 15, Level = LogLevel.Error, Message = "AI Image generation failed after {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void ImageGenerationFailed(this ILogger logger, Exception ex, double durationMs, string? traceId);

    [LoggerMessage(EventId = 16, Level = LogLevel.Warning, Message = "AI invocation observer reporting failed for connection '{ConnectionId}'. TraceId: {TraceId}")]
    public static partial void InvocationObserverFailed(this ILogger logger, Exception ex, string connectionId, string? traceId);

    [LoggerMessage(EventId = 17, Level = LogLevel.Information, Message = "AI Chat streaming aborted by caller after {DurationMs}ms. PromptTokens: {PromptTokens}, CompletionTokens: {CompletionTokens}. TraceId: {TraceId}")]
    public static partial void StreamingAborted(this ILogger logger, double durationMs, long promptTokens, long completionTokens, string? traceId);

    [LoggerMessage(EventId = 18, Level = LogLevel.Information, Message = "AI Chat request cancelled by caller after {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void ChatCancelled(this ILogger logger, double durationMs, string? traceId);

    [LoggerMessage(EventId = 19, Level = LogLevel.Information, Message = "AI Speech streaming aborted by caller after {DurationMs}ms. Model: {Model}. TraceId: {TraceId}")]
    public static partial void SpeechStreamingAborted(this ILogger logger, double durationMs, string? model, string? traceId);

    [LoggerMessage(EventId = 20, Level = LogLevel.Information, Message = "AI Audio transcription streaming aborted by caller after {DurationMs}ms. Model: {Model}. TraceId: {TraceId}")]
    public static partial void TranscriptionStreamingAborted(this ILogger logger, double durationMs, string? model, string? traceId);
}
