using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;

namespace VK.Blocks.AI.Synapse.EFCore.Cost.Internal;

/// <summary>
/// EF Core implementation of <see cref="IVKAICostLedger"/> using <see cref="IServiceScopeFactory"/>
/// so it can be safely consumed from Singleton cost-tracking pipelines.
/// </summary>
// [AP.01] [CS.03] [CS.04] [CS.07]
[VKTrace("synapse.efcore.cost_ledger")]
internal sealed class AICostLedger(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<AICostLedger> logger) : IVKAICostLedger
{
    private const int MaxEntriesPerQuery = 1000;

    private readonly IServiceScopeFactory _scopeFactory = VKGuard.NotNull(scopeFactory);
    private readonly TimeProvider _timeProvider = VKGuard.NotNull(timeProvider);
    private readonly ILogger<AICostLedger> _logger = VKGuard.NotNull(logger);

    public async ValueTask<bool> RecordAsync(VKAICostLedgerEntry entry, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(entry);
        cancellationToken.ThrowIfCancellationRequested();

        var startTimestamp = _timeProvider.GetTimestamp();
        using var scope = _scopeFactory.CreateScope();

        var tenantContext = scope.ServiceProvider.GetRequiredService<IVKTenantContext>();
        if (!tenantContext.IsResolved)
        {
            _logger.LogCostUnresolvedTenant("Record");
            return false;
        }

        var dbContext = scope.ServiceProvider.GetRequiredService<DbContext>();

        try
        {
            bool exists = await dbContext.Set<VKAICostLedgerEntity>()
                .AsNoTracking()
                .AnyAsync(e => e.InvocationId == entry.InvocationId, cancellationToken)
                .ConfigureAwait(false);

            if (exists)
            {
                CostDiagnostics.RecordCostOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "Record", true);
                return false;
            }

            var entity = new VKAICostLedgerEntity
            {
                InvocationId = entry.InvocationId,
                AttemptNo = entry.AttemptNo,
                ScopeKey = entry.ScopeKey.Value,
                TraceId = entry.Tags.TraceId,
                SessionId = entry.Tags.SessionId,
                RunId = entry.Tags.RunId,
                Provider = entry.Provider,
                ModelId = entry.ModelId,
                IsPriced = entry.Cost.IsPriced,
                Amount = entry.Cost.Amount,
                PromptTokens = entry.Usage.PromptTokens,
                CompletionTokens = entry.Usage.CompletionTokens,
                CachedTokens = entry.Usage.CachedTokens,
                ReasoningTokens = entry.Usage.ReasoningTokens,
                DurationMs = (long)entry.Usage.Duration.TotalMilliseconds,
                EstimatedCost = entry.Usage.EstimatedCost,
                RecordedAt = entry.RecordedAt
            };

            await dbContext.Set<VKAICostLedgerEntity>().AddAsync(entity, cancellationToken).ConfigureAwait(false);
            await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            CostDiagnostics.RecordCostOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "Record", true);
            return true;
        }
        catch (DbUpdateException ex)
        {
            bool concurrentDuplicate = await dbContext.Set<VKAICostLedgerEntity>()
                .AsNoTracking()
                .AnyAsync(e => e.InvocationId == entry.InvocationId, cancellationToken)
                .ConfigureAwait(false);

            if (concurrentDuplicate)
            {
                CostDiagnostics.RecordCostOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "Record", true);
                return false;
            }

            CostDiagnostics.RecordCostOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "Record", false);
            CostDiagnostics.RecordCostError("Record");
            _logger.LogCostOperationError(ex, "Record", entry.ScopeKey.Value);
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            CostDiagnostics.RecordCostOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "Record", false);
            CostDiagnostics.RecordCostError("Record");
            _logger.LogCostOperationError(ex, "Record", entry.ScopeKey.Value);
            throw;
        }
    }

    public async ValueTask<decimal> GetTotalCostAsync(
        VKAIScopeKey scopeKey,
        VKAICorrelationTags? tags = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var startTimestamp = _timeProvider.GetTimestamp();
        using var scope = _scopeFactory.CreateScope();

        var tenantContext = scope.ServiceProvider.GetRequiredService<IVKTenantContext>();
        if (!tenantContext.IsResolved)
        {
            _logger.LogCostUnresolvedTenant("GetTotalCost");
            return 0m;
        }

        try
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<DbContext>();

            var query = ApplyFilters(dbContext.Set<VKAICostLedgerEntity>().AsNoTracking(), scopeKey, tags)
                .Where(e => e.IsPriced);

            decimal total = await query
                .SumAsync(e => (decimal?)e.Amount, cancellationToken)
                .ConfigureAwait(false) ?? 0m;

            CostDiagnostics.RecordCostOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "GetTotalCost", true);
            return total;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            CostDiagnostics.RecordCostOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "GetTotalCost", false);
            CostDiagnostics.RecordCostError("GetTotalCost");
            _logger.LogCostOperationError(ex, "GetTotalCost", scopeKey.Value);
            throw;
        }
    }

    /// <summary>
    /// Retrieves up to <see cref="MaxEntriesPerQuery"/> most recent ledger entries matching the specified scope and tags.
    /// </summary>
    public async ValueTask<IReadOnlyList<VKAICostLedgerEntry>> GetEntriesAsync(
        VKAIScopeKey scopeKey,
        VKAICorrelationTags? tags = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var startTimestamp = _timeProvider.GetTimestamp();
        using var scope = _scopeFactory.CreateScope();

        var tenantContext = scope.ServiceProvider.GetRequiredService<IVKTenantContext>();
        if (!tenantContext.IsResolved)
        {
            _logger.LogCostUnresolvedTenant("GetEntries");
            return [];
        }

        try
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<DbContext>();

            var entities = await ApplyFilters(dbContext.Set<VKAICostLedgerEntity>().AsNoTracking(), scopeKey, tags)
                .OrderByDescending(e => e.RecordedAt)
                .Take(MaxEntriesPerQuery)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            CostDiagnostics.RecordCostOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "GetEntries", true);
            return entities.Select(MapToDomain).ToList();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            CostDiagnostics.RecordCostOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "GetEntries", false);
            CostDiagnostics.RecordCostError("GetEntries");
            _logger.LogCostOperationError(ex, "GetEntries", scopeKey.Value);
            throw;
        }
    }

    private static IQueryable<VKAICostLedgerEntity> ApplyFilters(
        IQueryable<VKAICostLedgerEntity> query,
        VKAIScopeKey scopeKey,
        VKAICorrelationTags? tags)
    {
        query = query.Where(e => e.ScopeKey == scopeKey.Value);

        if (tags is null)
        {
            return query;
        }

        if (!string.IsNullOrWhiteSpace(tags.TraceId))
        {
            query = query.Where(e => e.TraceId == tags.TraceId);
        }

        if (!string.IsNullOrWhiteSpace(tags.SessionId))
        {
            query = query.Where(e => e.SessionId == tags.SessionId);
        }

        if (!string.IsNullOrWhiteSpace(tags.RunId))
        {
            query = query.Where(e => e.RunId == tags.RunId);
        }

        return query;
    }

    private static VKAICostLedgerEntry MapToDomain(VKAICostLedgerEntity entity) =>
        new()
        {
            InvocationId = entity.InvocationId,
            AttemptNo = entity.AttemptNo,
            ScopeKey = new VKAIScopeKey(entity.ScopeKey),
            Tags = new VKAICorrelationTags
            {
                TraceId = entity.TraceId,
                SessionId = entity.SessionId,
                RunId = entity.RunId
            },
            Provider = entity.Provider,
            ModelId = entity.ModelId,
            Cost = entity.IsPriced ? VKAICostResult.Priced(entity.Amount) : VKAICostResult.Unpriced,
            Usage = new VKAIUsageMetrics
            {
                PromptTokens = entity.PromptTokens,
                CompletionTokens = entity.CompletionTokens,
                CachedTokens = entity.CachedTokens,
                ReasoningTokens = entity.ReasoningTokens,
                Duration = TimeSpan.FromMilliseconds(entity.DurationMs),
                EstimatedCost = entity.EstimatedCost
            },
            RecordedAt = entity.RecordedAt
        };
}
