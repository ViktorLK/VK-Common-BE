using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Vestige.Common.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.Retention.Internal;

/// <summary>
/// Background worker executing bounded, interruptible split-TTL batch cleanup via <see cref="IVKAIAuditWriter.DeleteExpiredBatchAsync"/>.
/// </summary>
internal sealed class VestigeRetentionCleanupWorker(
    IVKAIAuditWriter writer,
    VKAIRetentionOptions options,
    TimeProvider timeProvider,
    ILogger<VestigeRetentionCleanupWorker> logger) : BackgroundService
{
    private readonly IVKAIAuditWriter _writer = VKGuard.NotNull(writer);
    private readonly VKAIRetentionOptions _options = VKGuard.NotNull(options);
    private readonly TimeProvider _timeProvider = VKGuard.NotNull(timeProvider);
    private readonly ILogger<VestigeRetentionCleanupWorker> _logger = VKGuard.NotNull(logger);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            return;
        }

        var interval = TimeSpan.FromMinutes(_options.CleanupIntervalMinutes);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, _timeProvider, stoppingToken).ConfigureAwait(false);
                await RunCleanupPassAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.RetentionCleanupException(ex, AIVestigeDiagnostics.GetTraceId());
            }
        }
    }

    internal async Task RunCleanupPassAsync(CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        int payloadsDeleted = await DrainDeleteAsync(nowUtc, payloadsOnly: true, cancellationToken).ConfigureAwait(false);
        int recordsDeleted = await DrainDeleteAsync(nowUtc, payloadsOnly: false, cancellationToken).ConfigureAwait(false);

        if (payloadsDeleted > 0 || recordsDeleted > 0)
        {
            AIVestigeDiagnostics.RecordRetentionDeleted(payloadsDeleted, recordsDeleted);
            _logger.RetentionCleanupCompleted(payloadsDeleted, recordsDeleted, AIVestigeDiagnostics.GetTraceId());
        }
    }

    private async Task<int> DrainDeleteAsync(
        DateTimeOffset cutoffUtc,
        bool payloadsOnly,
        CancellationToken cancellationToken)
    {
        int totalDeleted = 0;

        for (int batch = 0; batch < _options.MaxBatchesPerRun; batch++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = await _writer
                .DeleteExpiredBatchAsync(cutoffUtc, _options.CleanupBatchSize, payloadsOnly, cancellationToken)
                .ConfigureAwait(false);

            if (result.IsFailure)
            {
                _logger.RetentionCleanupFailed(
                    payloadsOnly ? "payloads" : "records",
                    result.FirstError.Code,
                    AIVestigeDiagnostics.GetTraceId());
                break;
            }

            totalDeleted += result.Value;
            if (result.Value < _options.CleanupBatchSize)
            {
                break;
            }
        }

        return totalDeleted;
    }
}
