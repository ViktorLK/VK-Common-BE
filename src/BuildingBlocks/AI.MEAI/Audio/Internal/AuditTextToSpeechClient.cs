#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.MEAI.Common.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Audio.Internal;

/// <summary>
/// Intercepts text-to-speech calls to log execution duration and model metadata without logging raw input text.
/// Adheres to CS.06 (TimeProvider injected) and OR.01 ([LoggerMessage]).
/// </summary>
internal sealed class AuditTextToSpeechClient(
    ITextToSpeechClient innerClient,
    ILogger logger,
    TimeProvider? timeProvider = null)
    : DelegatingTextToSpeechClient(VKGuard.NotNull(innerClient)), IVKStreamingSpeechClient
{
    private readonly ILogger _logger = VKGuard.NotNull(logger);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public bool SupportsStreaming
        => InnerClient is IVKStreamingSpeechClient { SupportsStreaming: true }
           || InnerClient.GetService(typeof(IVKStreamingSpeechClient)) is IVKStreamingSpeechClient { SupportsStreaming: true };

    public async Task<VKStreamingSpeechResponse> SynthesizeStreamAsync(
        string text,
        TextToSpeechOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(text);
        var streamingInner = InnerClient as IVKStreamingSpeechClient
            ?? InnerClient.GetService(typeof(IVKStreamingSpeechClient)) as IVKStreamingSpeechClient
            ?? throw new NotSupportedException("Inner text-to-speech client does not support streaming.");

        var startTimestamp = _timeProvider.GetTimestamp();
        var traceId = Activity.Current?.TraceId.ToString();

        try
        {
            var response = await streamingInner.SynthesizeStreamAsync(text, options, cancellationToken).ConfigureAwait(false);
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.SpeechCompleted(durationMs, response.ModelId ?? options?.ModelId, traceId);
            return response;
        }
        catch (Exception ex)
        {
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.SpeechFailed(ex, durationMs, traceId);
            throw;
        }
    }

    public override async Task<TextToSpeechResponse> GetAudioAsync(
        string text,
        TextToSpeechOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(text);
        var startTimestamp = _timeProvider.GetTimestamp();
        var traceId = Activity.Current?.TraceId.ToString();

        try
        {
            var response = await base.GetAudioAsync(text, options, cancellationToken).ConfigureAwait(false);
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.SpeechCompleted(durationMs, response.ModelId ?? options?.ModelId, traceId);
            return response;
        }
        catch (Exception ex)
        {
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.SpeechFailed(ex, durationMs, traceId);
            throw;
        }
    }

    public override async IAsyncEnumerable<TextToSpeechResponseUpdate> GetStreamingAudioAsync(
        string text,
        TextToSpeechOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(text);
        var startTimestamp = _timeProvider.GetTimestamp();
        var traceId = Activity.Current?.TraceId.ToString();

        IAsyncEnumerator<TextToSpeechResponseUpdate> enumerator;
        try
        {
            enumerator = base.GetStreamingAudioAsync(text, options, cancellationToken)
                .GetAsyncEnumerator(cancellationToken);
        }
        catch (Exception ex)
        {
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.SpeechFailed(ex, durationMs, traceId);
            throw;
        }

        string? modelId = options?.ModelId;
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
                catch (Exception ex)
                {
                    failed = true;
                    var failDurationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
                    _logger.SpeechFailed(ex, failDurationMs, traceId);
                    throw;
                }

                if (!hasNext)
                {
                    break;
                }

                var current = enumerator.Current;
                modelId ??= current.ModelId;
                yield return current;
            }

            completed = true;
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.SpeechCompleted(durationMs, modelId, traceId);
        }
        finally
        {
            if (!completed && !failed)
            {
                var abortDurationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
                _logger.SpeechStreamingAborted(abortDurationMs, modelId, traceId);
            }

            await enumerator.DisposeAsync().ConfigureAwait(false);
        }
    }
}
