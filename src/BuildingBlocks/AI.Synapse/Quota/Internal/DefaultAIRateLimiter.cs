using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.Quota.Internal;

/// <summary>
/// Bounded per-connection concurrency and RPM rate limiter backed by <see cref="System.Threading.RateLimiting"/> leases.
/// </summary>
// [AP.01] [CS.03]
internal sealed class DefaultAIRateLimiter : IVKAIRateLimiter, IDisposable
{
    private const int MaxTrackedKeys = 4096;

    private readonly VKQuotaOptions _defaults;
    private readonly ConcurrentDictionary<string, LimiterEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<LimiterEntry> _retiredEntries = [];
    private readonly object _syncRoot = new();
    private bool _disposed;

    public DefaultAIRateLimiter(VKQuotaOptions defaults)
    {
        _defaults = VKGuard.NotNull(defaults);
    }

    public bool HasAvailableCapacity(VKAIConnection connection)
        => HasAvailableCapacity(connection, estimatedTokens: 0);

    public bool HasAvailableCapacity(VKAIConnection connection, int estimatedTokens)
    {
        if (connection is null || string.IsNullOrWhiteSpace(connection.Id) || Volatile.Read(ref _disposed))
        {
            return false;
        }

        if (!_entries.TryGetValue(connection.Id, out var entry))
        {
            return estimatedTokens <= 0 || connection.TpmLimit is not (> 0 and int connTpm) || estimatedTokens <= connTpm;
        }

        (int maxConcurrency, int rpm, int tpm) = ResolveLimits(connection);
        if (!entry.Matches(maxConcurrency, rpm, tpm))
        {
            if (entry.IsIdle())
            {
                return tpm <= 0 || estimatedTokens <= 0 || estimatedTokens <= tpm;
            }

            RateLimiterStatistics? concurrencyStats = entry.Concurrency.GetStatistics();
            long inFlight = concurrencyStats is not null
                ? Math.Max(0, entry.MaxConcurrency - concurrencyStats.CurrentAvailablePermits)
                : 0;
            return inFlight < maxConcurrency && (tpm <= 0 || estimatedTokens <= 0 || estimatedTokens <= tpm);
        }

        RateLimiterStatistics? stats = entry.EffectiveLimiter.GetStatistics();
        if (stats is not null && stats.CurrentAvailablePermits <= 0)
        {
            return false;
        }

        if (entry.TpmBucket is not null && estimatedTokens > 0)
        {
            if (estimatedTokens > entry.Tpm)
            {
                return false;
            }

            RateLimiterStatistics? tpmStats = entry.TpmBucket.GetStatistics();
            if (tpmStats is not null && tpmStats.CurrentAvailablePermits < estimatedTokens)
            {
                return false;
            }
        }

        return true;
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Ownership of the acquired capacity lease is transferred to the caller.")]
    public ValueTask<IVKAICapacityLease> AcquireLeaseAsync(
        VKAIConnection connection,
        string? reservationId = null,
        CancellationToken cancellationToken = default)
        => AcquireLeaseAsync(connection, reservationId, estimatedTokens: 0, cancellationToken);

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Ownership of the acquired capacity lease is transferred to the caller.")]
    public ValueTask<IVKAICapacityLease> AcquireLeaseAsync(
        VKAIConnection connection,
        string? reservationId,
        int estimatedTokens,
        CancellationToken cancellationToken = default)
    {
        // [AP.01] boundary guard
        VKGuard.NotNull(connection);
        VKGuard.NotNullOrWhiteSpace(connection.Id);
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);

        var entry = GetOrCreateEntry(connection);

        var lease = entry.EffectiveLimiter.AttemptAcquire(1);
        if (!lease.IsAcquired)
        {
            return ValueTask.FromResult<IVKAICapacityLease>(CreateCapacityLease(lease, connection.Id, reservationId));
        }

        if (entry.TpmBucket is not null && estimatedTokens > 0)
        {
            if (estimatedTokens > entry.Tpm)
            {
                lease.Dispose();
                return ValueTask.FromResult<IVKAICapacityLease>(
                    new RateLimitingCapacityLease(lease: null, connection.Id, reservationId, retryAfter: null));
            }

            using var tpmLease = entry.TpmBucket.AttemptAcquire(estimatedTokens);
            if (!tpmLease.IsAcquired)
            {
                TimeSpan? tpmRetryAfter = tpmLease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan ra) && ra > TimeSpan.Zero
                    ? ra
                    : EstimateTpmRetryAfter(entry.TpmBucket, estimatedTokens, entry.Tpm);
                lease.Dispose();
                return ValueTask.FromResult<IVKAICapacityLease>(
                    new RateLimitingCapacityLease(lease: null, connection.Id, reservationId, tpmRetryAfter));
            }
        }

        return ValueTask.FromResult<IVKAICapacityLease>(CreateCapacityLease(lease, connection.Id, reservationId));
    }

    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            Volatile.Write(ref _disposed, true);

            foreach (var entry in _entries.Values)
            {
                entry.Dispose();
            }

            _entries.Clear();

            for (int i = 0; i < _retiredEntries.Count; i++)
            {
                _retiredEntries[i].Dispose();
            }

            _retiredEntries.Clear();
        }
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Failed leases are disposed immediately; acquired leases transfer ownership to RateLimitingCapacityLease.")]
    private static RateLimitingCapacityLease CreateCapacityLease(
        RateLimitLease lease,
        string connectionId,
        string? reservationId)
    {
        if (lease.IsAcquired)
        {
            return new RateLimitingCapacityLease(lease, connectionId, reservationId);
        }

        TimeSpan? retryAfter = lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan ra) && ra > TimeSpan.Zero
            ? ra
            : null;
        lease.Dispose();

        return new RateLimitingCapacityLease(lease: null, connectionId, reservationId, retryAfter);
    }

    private (int MaxConcurrency, int Rpm, int Tpm) ResolveLimits(VKAIConnection connection)
    {
        int maxConcurrency = connection.MaxConcurrency > 0
            ? connection.MaxConcurrency
            : Math.Max(1, _defaults.DefaultMaxConcurrency);
        int rpm = connection.RpmLimit ?? _defaults.DefaultRequestsPerMinute;
        int tpm = Math.Max(0, connection.TpmLimit ?? 0);
        return (maxConcurrency, Math.Max(0, rpm), tpm);
    }

    private LimiterEntry GetOrCreateEntry(VKAIConnection connection)
    {
        (int maxConcurrency, int rpm, int tpm) = ResolveLimits(connection);

        if (_entries.TryGetValue(connection.Id, out var existing) &&
            existing.Matches(maxConcurrency, rpm, tpm))
        {
            return existing;
        }

        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            DrainIdleRetiredEntriesLocked();

            if (_entries.TryGetValue(connection.Id, out existing))
            {
                if (existing.Matches(maxConcurrency, rpm, tpm))
                {
                    return existing;
                }

                var updated = new LimiterEntry(maxConcurrency, rpm, tpm);
                _entries[connection.Id] = updated;

                if (existing.IsIdle())
                {
                    existing.Dispose();
                }
                else
                {
                    _retiredEntries.Add(existing);
                }

                return updated;
            }

            if (_entries.Count >= MaxTrackedKeys)
            {
                EvictIdleEntryLocked();
            }

            var created = new LimiterEntry(maxConcurrency, rpm, tpm);
            _entries[connection.Id] = created;
            return created;
        }
    }

    private static TimeSpan EstimateTpmRetryAfter(TokenBucketRateLimiter limiter, int requiredTokens, int maxTpm)
    {
        RateLimiterStatistics? stats = limiter.GetStatistics();
        long available = stats is not null ? Math.Max(0, stats.CurrentAvailablePermits) : 0;
        long deficit = Math.Max(1, requiredTokens - available);
        double ratio = Math.Clamp((double)deficit / Math.Max(1, maxTpm), 0.0, 1.0);
        double estimatedMs = Math.Ceiling(ratio * 60_000.0);
        return TimeSpan.FromMilliseconds(Math.Max(1, estimatedMs));
    }

    private void EvictIdleEntryLocked()
    {
        foreach (var pair in _entries)
        {
            if (pair.Value.IsIdle() && _entries.TryRemove(KeyValuePair.Create(pair.Key, pair.Value)))
            {
                pair.Value.Dispose();
                return;
            }
        }
    }

    private void DrainIdleRetiredEntriesLocked()
    {
        for (int i = _retiredEntries.Count - 1; i >= 0; i--)
        {
            var entry = _retiredEntries[i];
            if (entry.IsIdle())
            {
                _retiredEntries.RemoveAt(i);
                entry.Dispose();
            }
        }
    }

    private sealed class LimiterEntry : IDisposable
    {
        public LimiterEntry(int maxConcurrency, int rpm, int tpm)
        {
            MaxConcurrency = maxConcurrency;
            Rpm = rpm;
            Tpm = tpm;

            Concurrency = new ConcurrencyLimiter(new ConcurrencyLimiterOptions
            {
                PermitLimit = maxConcurrency,
                QueueLimit = 0,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst
            });

            if (rpm > 0)
            {
                TokenBucket = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
                {
                    TokenLimit = rpm,
                    TokensPerPeriod = rpm,
                    ReplenishmentPeriod = TimeSpan.FromMinutes(1),
                    AutoReplenishment = true,
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                });
                EffectiveLimiter = RateLimiter.CreateChained(Concurrency, TokenBucket);
            }
            else
            {
                EffectiveLimiter = Concurrency;
            }

            if (tpm > 0)
            {
                TpmBucket = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
                {
                    TokenLimit = tpm,
                    TokensPerPeriod = tpm,
                    ReplenishmentPeriod = TimeSpan.FromMinutes(1),
                    AutoReplenishment = true,
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                });
            }
        }

        public int MaxConcurrency { get; }
        public int Rpm { get; }
        public int Tpm { get; }
        public ConcurrencyLimiter Concurrency { get; }
        public TokenBucketRateLimiter? TokenBucket { get; }
        public TokenBucketRateLimiter? TpmBucket { get; }
        public RateLimiter EffectiveLimiter { get; }

        public bool Matches(int maxConcurrency, int rpm, int tpm) =>
            MaxConcurrency == maxConcurrency && Rpm == rpm && Tpm == tpm;

        public bool IsIdle()
        {
            RateLimiterStatistics? stats = Concurrency.GetStatistics();
            return stats is not null
                && stats.CurrentQueuedCount == 0
                && stats.CurrentAvailablePermits >= MaxConcurrency;
        }

        public void Dispose()
        {
            if (!ReferenceEquals(EffectiveLimiter, Concurrency))
            {
                EffectiveLimiter.Dispose();
            }

            TpmBucket?.Dispose();
            TokenBucket?.Dispose();
            Concurrency.Dispose();
        }
    }

    private sealed class RateLimitingCapacityLease : IVKAICapacityLease
    {
        private RateLimitLease? _lease;

        public RateLimitingCapacityLease(
            RateLimitLease? lease,
            string connectionId,
            string? reservationId,
            TimeSpan? retryAfter = null)
        {
            _lease = lease;
            IsAcquired = lease is not null && lease.IsAcquired;
            ConnectionId = connectionId;
            ReservationId = reservationId;
            RetryAfter = retryAfter;
        }

        public bool IsAcquired { get; }
        public string ConnectionId { get; }
        public string? ReservationId { get; }
        public TimeSpan? RetryAfter { get; }

        public void Dispose()
        {
            Interlocked.Exchange(ref _lease, null)?.Dispose();
        }
    }
}
