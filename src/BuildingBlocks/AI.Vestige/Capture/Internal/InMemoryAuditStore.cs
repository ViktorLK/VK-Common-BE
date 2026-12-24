using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.Capture.Internal;

/// <summary>
/// Thread-safe bounded in-memory store serving as the co-located Fallback for both
/// <see cref="IVKAIAuditWriter"/> and <see cref="IVKAIAuditReader"/> ([ARCH-05]).
/// </summary>
internal sealed class InMemoryAuditStore(VKAICaptureOptions options) : IVKAIAuditWriter, IVKAIAuditReader
{
    private const int MaxPageSize = 200;
    private readonly int _maxRecords = Math.Max(1, VKGuard.NotNull(options).InMemoryMaxRecords);
    private readonly Lock _sync = new();
    private readonly LinkedList<VKAIAuditRecord> _records = new();
    private readonly Dictionary<Guid, VKAIAuditPayload> _payloadsByAuditId = [];

    public Task<VKResult> WriteBatchAsync(
        IReadOnlyList<VKAIAuditRecord> records,
        IReadOnlyList<VKAIAuditPayload> payloads,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(records);
        VKGuard.NotNull(payloads);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_sync)
        {
            foreach (var payload in payloads)
            {
                _payloadsByAuditId[payload.AuditId] = payload;
            }

            foreach (var record in records)
            {
                _records.AddLast(record);
                while (_records.Count > _maxRecords && _records.First is { } oldest)
                {
                    _records.RemoveFirst();
                    _payloadsByAuditId.Remove(oldest.Value.AuditId);
                }
            }
        }

        return Task.FromResult(VKResult.Success());
    }

    public Task<VKResult<int>> DeleteExpiredBatchAsync(
        DateTimeOffset cutoffUtc,
        int batchSize,
        bool payloadsOnly,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        int limit = Math.Max(1, batchSize);
        int deleted = 0;

        lock (_sync)
        {
            if (payloadsOnly)
            {
                var expiredKeys = new List<Guid>(limit);
                foreach (var (auditId, payload) in _payloadsByAuditId)
                {
                    if (payload.ExpiresAt is { } exp && exp <= cutoffUtc)
                    {
                        expiredKeys.Add(auditId);
                        if (expiredKeys.Count >= limit)
                        {
                            break;
                        }
                    }
                }

                foreach (var key in expiredKeys)
                {
                    if (_payloadsByAuditId.Remove(key))
                    {
                        deleted++;
                    }
                }
            }
            else
            {
                var node = _records.First;
                while (node is not null && deleted < limit)
                {
                    var next = node.Next;
                    if (node.Value.ExpiresAt is { } exp && exp <= cutoffUtc)
                    {
                        _payloadsByAuditId.Remove(node.Value.AuditId);
                        _records.Remove(node);
                        deleted++;
                    }

                    node = next;
                }
            }
        }

        return Task.FromResult(VKResult.Success(deleted));
    }

    public Task<VKResult<VKAIAuditPage>> QueryAsync(
        VKAIAuditQuery query,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        DateTimeOffset? cursorTimestamp = null;
        Guid? cursorId = null;
        if (!string.IsNullOrWhiteSpace(query.Cursor))
        {
            if (!TryParseCursor(query.Cursor, out var ts, out var id))
            {
                return Task.FromResult(VKResult.Failure<VKAIAuditPage>(VKAIVestigeErrors.InvalidCursor));
            }

            cursorTimestamp = ts;
            cursorId = id;
        }

        int pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
        List<VKAIAuditRecord> snapshot;

        lock (_sync)
        {
            snapshot = _records.ToList();
        }

        var filtered = snapshot
            .Where(r => string.Equals(r.TenantId, query.TenantId, StringComparison.Ordinal))
            .Where(r => query.SubjectId is null || string.Equals(r.SubjectId, query.SubjectId, StringComparison.Ordinal))
            .Where(r => query.SessionId is null || string.Equals(r.SessionId, query.SessionId, StringComparison.Ordinal))
            .Where(r => query.TurnId is null || string.Equals(r.TurnId, query.TurnId, StringComparison.Ordinal))
            .Where(r => query.TraceId is null || string.Equals(r.TraceId, query.TraceId, StringComparison.Ordinal))
            .Where(r => !query.Origin.HasValue || r.Origin == query.Origin.Value)
            .Where(r => !query.RecordKind.HasValue || r.RecordKind == query.RecordKind.Value)
            .Where(r => !query.Outcome.HasValue || r.Outcome == query.Outcome.Value)
            .Where(r => !query.FromUtc.HasValue || r.CreatedAt >= query.FromUtc.Value)
            .Where(r => !query.ToUtc.HasValue || r.CreatedAt <= query.ToUtc.Value)
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.AuditId)
            .AsEnumerable();

        if (cursorTimestamp.HasValue && cursorId.HasValue)
        {
            filtered = filtered.Where(r =>
                r.CreatedAt < cursorTimestamp.Value ||
                (r.CreatedAt == cursorTimestamp.Value && r.AuditId.CompareTo(cursorId.Value) < 0));
        }

        var pageItems = filtered.Take(pageSize + 1).ToList();
        bool hasMore = pageItems.Count > pageSize;
        if (hasMore)
        {
            pageItems.RemoveAt(pageItems.Count - 1);
        }

        string? nextCursor = hasMore && pageItems.Count > 0
            ? FormatCursor(pageItems[^1].CreatedAt, pageItems[^1].AuditId)
            : null;

        return Task.FromResult(VKResult.Success(new VKAIAuditPage
        {
            Items = pageItems,
            NextCursor = nextCursor,
            HasMore = hasMore
        }));
    }

    public Task<VKResult<VKAIAuditPayload?>> GetPayloadAsync(
        string tenantId,
        Guid auditId,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(tenantId);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_sync)
        {
            if (_payloadsByAuditId.TryGetValue(auditId, out var payload) &&
                string.Equals(payload.TenantId, tenantId, StringComparison.Ordinal))
            {
                return Task.FromResult(VKResult.Success<VKAIAuditPayload?>(payload));
            }
        }

        return Task.FromResult(VKResult.Failure<VKAIAuditPayload?>(VKAIVestigeErrors.PayloadNotFound));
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
