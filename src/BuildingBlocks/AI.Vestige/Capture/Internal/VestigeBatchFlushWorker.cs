using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Vestige.Common.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.Capture.Internal;

/// <summary>
/// Background worker draining <see cref="VestigeAuditChannel"/> in bounded batches with graceful shutdown flush.
/// </summary>
internal sealed class VestigeBatchFlushWorker(
    VestigeAuditChannel channel,
    VestigeRuntimeHealthState healthState,
    IVKAIAuditWriter writer,
    VKAICaptureOptions options,
    TimeProvider timeProvider,
    ILogger<VestigeBatchFlushWorker> logger) : BackgroundService
{
    private readonly VestigeAuditChannel _channel = VKGuard.NotNull(channel);
    private readonly VestigeRuntimeHealthState _healthState = VKGuard.NotNull(healthState);
    private readonly IVKAIAuditWriter _writer = VKGuard.NotNull(writer);
    private readonly VKAICaptureOptions _options = VKGuard.NotNull(options);
    private readonly TimeProvider _timeProvider = VKGuard.NotNull(timeProvider);
    private readonly ILogger<VestigeBatchFlushWorker> _logger = VKGuard.NotNull(logger);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            return;
        }

        var records = new List<VKAIAuditRecord>(_options.BatchSize);
        var payloads = new List<VKAIAuditPayload>(_options.BatchSize);
        var flushInterval = TimeSpan.FromMilliseconds(_options.FlushIntervalMs);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await _channel.Reader.WaitToReadAsync(stoppingToken).ConfigureAwait(false))
                {
                    break;
                }

                await DrainBatchAsync(records, payloads, flushInterval, stoppingToken).ConfigureAwait(false);
                if (records.Count > 0)
                {
                    await FlushAsync(records, payloads, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        // Graceful shutdown drain of any remaining buffered records
        DrainRemainingSync(records, payloads);
        if (records.Count > 0)
        {
            await FlushAsync(records, payloads, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task DrainBatchAsync(
        List<VKAIAuditRecord> records,
        List<VKAIAuditPayload> payloads,
        TimeSpan flushInterval,
        CancellationToken cancellationToken)
    {
        var deadline = _timeProvider.GetTimestamp();

        while (records.Count < _options.BatchSize)
        {
            if (_channel.Reader.TryRead(out var item))
            {
                records.Add(item.Record);
                if (item.Payload is not null)
                {
                    payloads.Add(item.Payload);
                }

                continue;
            }

            var elapsed = _timeProvider.GetElapsedTime(deadline);
            if (elapsed >= flushInterval || records.Count > 0)
            {
                var remaining = flushInterval - elapsed;
                if (remaining <= TimeSpan.Zero)
                {
                    break;
                }

                using var timerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timerCts.CancelAfter(remaining);
                try
                {
                    if (!await _channel.Reader.WaitToReadAsync(timerCts.Token).ConfigureAwait(false))
                    {
                        break;
                    }
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private void DrainRemainingSync(List<VKAIAuditRecord> records, List<VKAIAuditPayload> payloads)
    {
        while (_channel.Reader.TryRead(out var item))
        {
            records.Add(item.Record);
            if (item.Payload is not null)
            {
                payloads.Add(item.Payload);
            }
        }
    }

    private async Task FlushAsync(
        List<VKAIAuditRecord> records,
        List<VKAIAuditPayload> payloads,
        CancellationToken cancellationToken)
    {
        int count = records.Count;
        _healthState.OnDequeued(count);
        AIVestigeDiagnostics.RecordDequeued(count);
        AIVestigeDiagnostics.RecordQueueUtilization(_healthState.QueueUtilization);
        long startTimestamp = _timeProvider.GetTimestamp();
        string traceId = AIVestigeDiagnostics.GetTraceId();

        try
        {
            var result = await _writer.WriteBatchAsync(records, payloads, cancellationToken).ConfigureAwait(false);
            double durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;

            if (result.IsFailure)
            {
                _healthState.OnWriteFailed();
                AIVestigeDiagnostics.RecordBatchWriteFailed(durationMs);
                _logger.BatchWriteFailed(count, result.FirstError.Code, durationMs, traceId);
            }
            else
            {
                _healthState.OnWriteSucceeded();
                AIVestigeDiagnostics.RecordBatchWritten(count, durationMs);
                _logger.BatchFlushed(count, durationMs, traceId);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _healthState.OnWriteFailed();
            double durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            AIVestigeDiagnostics.RecordBatchWriteFailed(durationMs);
            _logger.BatchWriteException(ex, count, traceId);
        }
        finally
        {
            records.Clear();
            payloads.Clear();
        }
    }
}
