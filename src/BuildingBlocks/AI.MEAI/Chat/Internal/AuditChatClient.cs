using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.MEAI.Common.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Chat.Internal;

/// <summary>
/// Intercepts chat messages and logs request execution, duration, and token usage via ILogger.
/// Adheres to CS.06 (TimeProvider injected) and OR.01 ([LoggerMessage]).
/// </summary>
internal sealed class AuditChatClient : DelegatingChatClient
{
    private readonly ILogger _logger;
    private readonly TimeProvider _timeProvider;

    public AuditChatClient(IChatClient innerClient, ILogger logger, TimeProvider? timeProvider = null)
        : base(innerClient)
    {
        _logger = VKGuard.NotNull(logger);
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var startTimestamp = _timeProvider.GetTimestamp();
        var traceId = Activity.Current?.TraceId.ToString();
        try
        {
            var response = await base.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            var promptTokens = response.Usage?.InputTokenCount ?? 0;
            var completionTokens = response.Usage?.OutputTokenCount ?? 0;
            _logger.ChatCompleted(durationMs, response.ModelId, promptTokens, completionTokens, traceId);
            return response;
        }
        catch (Exception ex)
        {
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.ChatFailed(ex, durationMs, traceId);
            throw;
        }
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var startTimestamp = _timeProvider.GetTimestamp();
        var traceId = Activity.Current?.TraceId.ToString();
        IAsyncEnumerator<ChatResponseUpdate> enumerator;
        try
        {
            enumerator = base.GetStreamingResponseAsync(messages, options, cancellationToken).GetAsyncEnumerator(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.StreamingInitFailed(ex, traceId);
            throw;
        }

        long promptTokens = 0;
        long completionTokens = 0;
        bool completed = false;
        bool failed = false;

        try
        {
            while (true)
            {
                bool hasNext;
                try
                {
                    hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    failed = true;
                    var cancelDurationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
                    _logger.ChatCancelled(cancelDurationMs, traceId);
                    throw;
                }
                catch (Exception ex)
                {
                    failed = true;
                    var failDurationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
                    _logger.ChatFailed(ex, failDurationMs, traceId);
                    throw;
                }

                if (!hasNext)
                {
                    break;
                }

                var current = enumerator.Current;
                if (current.Contents is not null)
                {
                    foreach (var content in current.Contents)
                    {
                        if (content is UsageContent uc && uc.Details is not null)
                        {
                            promptTokens = uc.Details.InputTokenCount ?? promptTokens;
                            completionTokens = uc.Details.OutputTokenCount ?? completionTokens;
                        }
                    }
                }

                yield return current;
            }

            completed = true;
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.StreamingCompleted(durationMs, promptTokens, completionTokens, traceId);
        }
        finally
        {
            if (!completed && !failed)
            {
                var abortDurationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
                _logger.StreamingAborted(abortDurationMs, promptTokens, completionTokens, traceId);
            }

            await enumerator.DisposeAsync().ConfigureAwait(false);
        }
    }
}
