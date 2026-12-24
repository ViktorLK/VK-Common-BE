using System;
using System.Collections.Generic;
using System.Globalization;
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
/// Read-only EF Core implementation of <see cref="IVKAIAuditReader"/> enforcing AsNoTracking,
/// explicit tenant scoping, and keyset cursor pagination ([CS.04], [VST-04]).
/// </summary>
internal sealed class AIAuditReader(
    IServiceScopeFactory scopeFactory,
    VKAIQueryOptions queryOptions,
    ILogger<AIAuditReader> logger) : IVKAIAuditReader
{
    private readonly IServiceScopeFactory _scopeFactory = VKGuard.NotNull(scopeFactory);
    private readonly VKAIQueryOptions _queryOptions = VKGuard.NotNull(queryOptions);
    private readonly ILogger<AIAuditReader> _logger = VKGuard.NotNull(logger);

    public async Task<VKResult<VKAIAuditPage>> QueryAsync(
        VKAIAuditQuery query,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(query);
        VKGuard.NotNullOrWhiteSpace(query.TenantId);
        cancellationToken.ThrowIfCancellationRequested();

        DateTimeOffset? cursorTimestamp = null;
        Guid? cursorId = null;
        if (!string.IsNullOrWhiteSpace(query.Cursor))
        {
            if (!TryParseCursor(query.Cursor, out var ts, out var id))
            {
                return VKResult.Failure<VKAIAuditPage>(VKAIVestigeErrors.InvalidCursor);
            }

            cursorTimestamp = ts;
            cursorId = id;
        }

        int pageSize = Math.Clamp(query.PageSize, 1, _queryOptions.MaxPageSize);

        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<DbContext>();

        try
        {
            IQueryable<VKAIAuditRecordEntity> q = dbContext.Set<VKAIAuditRecordEntity>()
                .AsNoTracking()
                .Where(r => r.TenantId == query.TenantId);

            if (query.SubjectId is not null)
            {
                q = q.Where(r => r.SubjectId == query.SubjectId);
            }

            if (query.SessionId is not null)
            {
                q = q.Where(r => r.SessionId == query.SessionId);
            }

            if (query.TurnId is not null)
            {
                q = q.Where(r => r.TurnId == query.TurnId);
            }

            if (query.TraceId is not null)
            {
                q = q.Where(r => r.TraceId == query.TraceId);
            }

            if (query.Origin.HasValue)
            {
                var origin = query.Origin.Value;
                q = q.Where(r => r.Origin == origin);
            }

            if (query.RecordKind.HasValue)
            {
                var kind = query.RecordKind.Value;
                q = q.Where(r => r.RecordKind == kind);
            }

            if (query.Outcome.HasValue)
            {
                var outcome = query.Outcome.Value;
                q = q.Where(r => r.Outcome == outcome);
            }

            if (query.FromUtc.HasValue)
            {
                var fromUtc = query.FromUtc.Value;
                q = q.Where(r => r.CreatedAt >= fromUtc);
            }

            if (query.ToUtc.HasValue)
            {
                var toUtc = query.ToUtc.Value;
                q = q.Where(r => r.CreatedAt <= toUtc);
            }

            if (cursorTimestamp.HasValue && cursorId.HasValue)
            {
                var cTs = cursorTimestamp.Value;
                var cId = cursorId.Value;
                q = q.Where(r => r.CreatedAt < cTs || (r.CreatedAt == cTs && r.AuditId.CompareTo(cId) < 0));
            }

            var entities = await q
                .OrderByDescending(r => r.CreatedAt)
                .ThenByDescending(r => r.AuditId)
                .Take(pageSize + 1)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            bool hasMore = entities.Count > pageSize;
            if (hasMore)
            {
                entities.RemoveAt(entities.Count - 1);
            }

            var items = new List<VKAIAuditRecord>(entities.Count);
            foreach (var entity in entities)
            {
                items.Add(entity.ToDomain());
            }

            string? nextCursor = hasMore && items.Count > 0
                ? FormatCursor(items[^1].CreatedAt, items[^1].AuditId)
                : null;

            return VKResult.Success(new VKAIAuditPage
            {
                Items = items,
                NextCursor = nextCursor,
                HasMore = hasMore
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.QueryError(ex, query.TenantId, AIVestigeEFCoreDiagnostics.GetTraceId());
            return VKResult.Failure<VKAIAuditPage>(VKPersistenceErrors.Database.ExecutionFailed);
        }
    }

    public async Task<VKResult<VKAIAuditPayload?>> GetPayloadAsync(
        string tenantId,
        Guid auditId,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(tenantId);
        cancellationToken.ThrowIfCancellationRequested();

        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<DbContext>();

        try
        {
            var entity = await dbContext.Set<VKAIAuditPayloadEntity>()
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.AuditId == auditId, cancellationToken)
                .ConfigureAwait(false);

            return entity is null
                ? VKResult.Failure<VKAIAuditPayload?>(VKAIVestigeErrors.PayloadNotFound)
                : VKResult.Success<VKAIAuditPayload?>(entity.ToDomain());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.GetPayloadError(ex, auditId, tenantId, AIVestigeEFCoreDiagnostics.GetTraceId());
            return VKResult.Failure<VKAIAuditPayload?>(VKPersistenceErrors.Database.ExecutionFailed);
        }
    }

    private static string FormatCursor(DateTimeOffset createdAt, Guid auditId)
        => string.Create(CultureInfo.InvariantCulture, $"{createdAt.UtcTicks}|{auditId:N}");

    private static bool TryParseCursor(string cursor, out DateTimeOffset createdAt, out Guid auditId)
    {
        createdAt = default;
        auditId = default;

        int sep = cursor.IndexOf('|');
        if (sep <= 0 || sep >= cursor.Length - 1)
        {
            return false;
        }

        if (!long.TryParse(cursor.AsSpan(0, sep), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks))
        {
            return false;
        }

        if (!Guid.TryParseExact(cursor.AsSpan(sep + 1), "N", out auditId))
        {
            return false;
        }

        createdAt = new DateTimeOffset(ticks, TimeSpan.Zero);
        return true;
    }
}
