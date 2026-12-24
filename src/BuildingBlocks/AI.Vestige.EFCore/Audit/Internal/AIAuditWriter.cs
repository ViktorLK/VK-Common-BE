using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Vestige.EFCore.Common.Diagnostics.Internal;
using VK.Blocks.Core;
using VK.Blocks.Persistence;

namespace VK.Blocks.AI.Vestige.EFCore.Audit.Internal;

/// <summary>
/// EF Core implementation of <see cref="IVKAIAuditWriter"/> using <see cref="IServiceScopeFactory"/>
/// so it can be safely invoked from Singleton background workers ([CS.03], [CS.04], [CS.07]).
/// </summary>
internal sealed class AIAuditWriter(
    IServiceScopeFactory scopeFactory,
    ILogger<AIAuditWriter> logger) : IVKAIAuditWriter
{
    private readonly IServiceScopeFactory _scopeFactory = VKGuard.NotNull(scopeFactory);
    private readonly ILogger<AIAuditWriter> _logger = VKGuard.NotNull(logger);

    public async Task<VKResult> WriteBatchAsync(
        IReadOnlyList<VKAIAuditRecord> records,
        IReadOnlyList<VKAIAuditPayload> payloads,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(records);
        VKGuard.NotNull(payloads);
        cancellationToken.ThrowIfCancellationRequested();

        if (records.Count == 0 && payloads.Count == 0)
        {
            return VKResult.Success();
        }

        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<DbContext>();

        try
        {
            if (records.Count > 0)
            {
                var recordEntities = new List<VKAIAuditRecordEntity>(records.Count);
                foreach (var record in records)
                {
                    recordEntities.Add(record.ToEntity());
                }

                await dbContext.Set<VKAIAuditRecordEntity>()
                    .AddRangeAsync(recordEntities, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (payloads.Count > 0)
            {
                var payloadEntities = new List<VKAIAuditPayloadEntity>(payloads.Count);
                foreach (var payload in payloads)
                {
                    payloadEntities.Add(payload.ToEntity());
                }

                await dbContext.Set<VKAIAuditPayloadEntity>()
                    .AddRangeAsync(payloadEntities, cancellationToken)
                    .ConfigureAwait(false);
            }

            await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return VKResult.Success();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.WriteBatchError(ex, records.Count, payloads.Count, AIVestigeEFCoreDiagnostics.GetTraceId());
            return VKResult.Failure(VKAIVestigeErrors.WriteFailed);
        }
    }

    public async Task<VKResult<int>> DeleteExpiredBatchAsync(
        DateTimeOffset cutoffUtc,
        int batchSize,
        bool payloadsOnly,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        int limit = Math.Max(1, batchSize);

        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<DbContext>();

        try
        {
            if (payloadsOnly)
            {
                var expiredPayloadIds = await dbContext.Set<VKAIAuditPayloadEntity>()
                    .AsNoTracking()
                    .Where(p => p.ExpiresAt != null && p.ExpiresAt <= cutoffUtc)
                    .OrderBy(p => p.ExpiresAt)
                    .Select(p => p.PayloadRefId)
                    .Take(limit)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

                if (expiredPayloadIds.Count == 0)
                {
                    return VKResult.Success(0);
                }

                int deletedPayloads = await dbContext.Set<VKAIAuditPayloadEntity>()
                    .Where(p => expiredPayloadIds.Contains(p.PayloadRefId))
                    .ExecuteDeleteAsync(cancellationToken)
                    .ConfigureAwait(false);

                return VKResult.Success(deletedPayloads);
            }

            var expiredRecordIds = await dbContext.Set<VKAIAuditRecordEntity>()
                .AsNoTracking()
                .Where(r => r.ExpiresAt != null && r.ExpiresAt <= cutoffUtc)
                .OrderBy(r => r.ExpiresAt)
                .Select(r => r.AuditId)
                .Take(limit)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            if (expiredRecordIds.Count == 0)
            {
                return VKResult.Success(0);
            }

            // Delete child payloads first to avoid orphan rows during metadata cleanup.
            await dbContext.Set<VKAIAuditPayloadEntity>()
                .Where(p => expiredRecordIds.Contains(p.AuditId))
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);

            int deletedRecords = await dbContext.Set<VKAIAuditRecordEntity>()
                .Where(r => expiredRecordIds.Contains(r.AuditId))
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);

            return VKResult.Success(deletedRecords);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.DeleteExpiredError(
                ex,
                payloadsOnly ? "payloads" : "records",
                cutoffUtc,
                AIVestigeEFCoreDiagnostics.GetTraceId());
            return VKResult.Failure<int>(VKPersistenceErrors.Database.ExecutionFailed);
        }
    }
}
