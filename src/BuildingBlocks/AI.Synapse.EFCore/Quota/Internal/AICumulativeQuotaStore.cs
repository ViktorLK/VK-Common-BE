using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;

namespace VK.Blocks.AI.Synapse.EFCore.Quota.Internal;

/// <summary>
/// EF Core implementation of <see cref="IVKAICumulativeQuotaStore"/> using <see cref="IServiceScopeFactory"/>
/// so it can be safely consumed from Singleton quota-tracking pipelines.
/// </summary>
// [AP.01] [CS.03] [CS.04] [CS.06] [CS.07]
[VKTrace("synapse.efcore.cumulative_quota_store")]
internal sealed class AICumulativeQuotaStore(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<AICumulativeQuotaStore> logger) : IVKAICumulativeQuotaStore
{
    private readonly IServiceScopeFactory _scopeFactory = VKGuard.NotNull(scopeFactory);
    private readonly TimeProvider _timeProvider = VKGuard.NotNull(timeProvider);
    private readonly ILogger<AICumulativeQuotaStore> _logger = VKGuard.NotNull(logger);

    public async ValueTask<VKCumulativeQuotaUsage> GetUsageAsync(
        VKAIScopeKey scopeKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var startTimestamp = _timeProvider.GetTimestamp();
        using var scope = _scopeFactory.CreateScope();

        var tenantContext = scope.ServiceProvider.GetRequiredService<IVKTenantContext>();
        if (!tenantContext.IsResolved)
        {
            _logger.LogQuotaUnresolvedTenant("GetUsage");
            return new VKCumulativeQuotaUsage { TotalTokens = 0, TotalCost = 0m };
        }

        try
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<DbContext>();

            var entity = await dbContext.Set<VKAICumulativeQuotaEntity>()
                .AsNoTracking()
                .Where(e => e.ScopeKey == scopeKey.Value)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            QuotaDiagnostics.RecordQuotaOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "GetUsage", true);

            if (entity is null)
            {
                return new VKCumulativeQuotaUsage { TotalTokens = 0, TotalCost = 0m };
            }

            return new VKCumulativeQuotaUsage
            {
                TotalTokens = entity.TotalTokens,
                TotalCost = entity.TotalCost
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            QuotaDiagnostics.RecordQuotaOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "GetUsage", false);
            QuotaDiagnostics.RecordQuotaError("GetUsage");
            _logger.LogQuotaOperationError(ex, "GetUsage", scopeKey.Value);
            throw;
        }
    }

    public async ValueTask RecordUsageAsync(
        VKAIScopeKey scopeKey,
        long tokens,
        decimal cost,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var startTimestamp = _timeProvider.GetTimestamp();
        using var scope = _scopeFactory.CreateScope();

        var tenantContext = scope.ServiceProvider.GetRequiredService<IVKTenantContext>();
        if (!tenantContext.IsResolved)
        {
            _logger.LogQuotaUnresolvedTenant("RecordUsage");
            return;
        }

        long safeTokens = Math.Max(0L, tokens);
        decimal safeCost = Math.Max(0m, cost);
        var now = _timeProvider.GetUtcNow();
        var dbContext = scope.ServiceProvider.GetRequiredService<DbContext>();

        try
        {
            int updated = await TryAtomicIncrementAsync(dbContext, scopeKey.Value, safeTokens, safeCost, now, cancellationToken)
                .ConfigureAwait(false);

            if (updated == 0)
            {
                var created = new VKAICumulativeQuotaEntity
                {
                    ScopeKey = scopeKey.Value,
                    TotalTokens = safeTokens,
                    TotalCost = safeCost,
                    UpdatedAt = now
                };

                await dbContext.Set<VKAICumulativeQuotaEntity>().AddAsync(created, cancellationToken).ConfigureAwait(false);
                try
                {
                    await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (DbUpdateException)
                {
                    // Another concurrent writer inserted the row first; retry atomic increment once (BASE-13).
                    dbContext.Entry(created).State = EntityState.Detached;
                    int retried = await TryAtomicIncrementAsync(dbContext, scopeKey.Value, safeTokens, safeCost, now, cancellationToken)
                        .ConfigureAwait(false);
                    if (retried == 0)
                    {
                        throw;
                    }
                }
            }

            QuotaDiagnostics.RecordQuotaOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "RecordUsage", true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            QuotaDiagnostics.RecordQuotaOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "RecordUsage", false);
            QuotaDiagnostics.RecordQuotaError("RecordUsage");
            _logger.LogQuotaOperationError(ex, "RecordUsage", scopeKey.Value);
            throw;
        }
    }

    private static Task<int> TryAtomicIncrementAsync(
        DbContext dbContext,
        string scopeKey,
        long safeTokens,
        decimal safeCost,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.Set<VKAICumulativeQuotaEntity>()
            .Where(e => e.ScopeKey == scopeKey)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(e => e.TotalTokens, e => e.TotalTokens + safeTokens)
                    .SetProperty(e => e.TotalCost, e => e.TotalCost + safeCost)
                    .SetProperty(e => e.UpdatedAt, now),
                cancellationToken);
}
