#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.MEAI.Common.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Audio.Internal;

/// <summary>
/// Intercepts speech-to-text transcription calls to log execution duration and model metadata without logging transcripts.
/// Adheres to CS.06 (TimeProvider injected) and OR.01 ([LoggerMessage]).
/// </summary>
internal sealed class AuditSpeechToTextClient(
    ISpeechToTextClient innerClient,
    ILogger logger,
    TimeProvider? timeProvider = null)
    : DelegatingSpeechToTextClient(VKGuard.NotNull(innerClient))
{
    private readonly ILogger _logger = VKGuard.NotNull(logger);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public override async Task<SpeechToTextResponse> GetTextAsync(
        Stream audioSpeechStream,
        SpeechToTextOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(audioSpeechStream);
        var startTimestamp = _timeProvider.GetTimestamp();
        var traceId = Activity.Current?.TraceId.ToString();

        try
        {
            var response = await base.GetTextAsync(audioSpeechStream, options, cancellationToken).ConfigureAwait(false);
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.TranscriptionCompleted(durationMs, response.ModelId ?? options?.ModelId, traceId);
            return response;
        }
        catch (Exception ex)
        {
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.TranscriptionFailed(ex, durationMs, traceId);
            throw;
        }
    }

    public override async IAsyncEnumerable<SpeechToTextResponseUpdate> GetStreamingTextAsync(
        Stream audioSpeechStream,
        SpeechToTextOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(audioSpeechStream);
        var startTimestamp = _timeProvider.GetTimestamp();
        var traceId = Activity.Current?.TraceId.ToString();

        IAsyncEnumerator<SpeechToTextResponseUpdate> enumerator;
        try
        {
            enumerator = base.GetStreamingTextAsync(audioSpeechStream, options, cancellationToken)
                .GetAsyncEnumerator(cancellationToken);
        }
        catch (Exception ex)
        {
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.TranscriptionFailed(ex, durationMs, traceId);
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
                    _logger.TranscriptionFailed(ex, failDurationMs, traceId);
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
            _logger.TranscriptionCompleted(durationMs, modelId, traceId);
        }
        finally
        {
            if (!completed && !failed)
            {
                var abortDurationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
                _logger.TranscriptionStreamingAborted(abortDurationMs, modelId, traceId);
            }

            await enumerator.DisposeAsync().ConfigureAwait(false);
        }
    }
}
