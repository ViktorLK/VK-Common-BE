using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Microsoft.Extensions.Options;

namespace VK.Blocks.Resilience.Retry.Internal;

// [AP.01] sealed
internal sealed class DefaultRetryBudget : IVKRetryBudget
{
    private sealed class BudgetWindow
    {
        public Queue<DateTimeOffset> RequestTimestamps { get; } = new();
        public Queue<DateTimeOffset> RetryTimestamps { get; } = new();
        public object LockObject { get; } = new();
    }

    private const string GlobalKey = "__global__";
    private const int MaxTrackedKeys = 4096;
    private static readonly TimeSpan s_windowDuration = TimeSpan.FromSeconds(1);
    private static readonly VKRetryOptions s_defaultOptions = new();

    private readonly ConcurrentDictionary<string, BudgetWindow> _windows = new(StringComparer.Ordinal);
    private readonly VKRetryOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly IOptionsMonitor<VKRetryOptions>? _optionsMonitor;

    public DefaultRetryBudget(
        VKRetryOptions? options = null,
        TimeProvider? timeProvider = null,
        IOptionsMonitor<VKRetryOptions>? optionsMonitor = null)
    {
        _options = options ?? s_defaultOptions;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _optionsMonitor = optionsMonitor;
    }

    private VKRetryOptions CurrentOptions
    {
        get
        {
            if (_optionsMonitor is null)
            {
                return _options;
            }

            var monitored = _optionsMonitor.CurrentValue;
            if (!Equals(monitored, s_defaultOptions) || Equals(_options, s_defaultOptions))
            {
                return monitored;
            }

            return _options;
        }
    }

    /// <inheritdoc />
    public void RecordRequest(string? key = null)
    {
        var bucketKey = NormalizeKey(key);
        var now = _timeProvider.GetUtcNow();
        var window = GetOrCreateWindow(bucketKey, now);

        lock (window.LockObject)
        {
            EvictExpired(window, now);
            window.RequestTimestamps.Enqueue(now);
        }
    }

    /// <inheritdoc />
    public bool TryAcquireRetryPermit(string? key = null)
    {
        var bucketKey = NormalizeKey(key);
        var now = _timeProvider.GetUtcNow();
        var window = GetOrCreateWindow(bucketKey, now);
        var options = CurrentOptions;

        lock (window.LockObject)
        {
            EvictExpired(window, now);

            int ratioPermits = (int)Math.Floor(window.RequestTimestamps.Count * options.RetryBudgetRatio);
            int allowedPermits = Math.Max(ratioPermits, options.MinRetriesPerSecond);

            if (window.RetryTimestamps.Count >= allowedPermits)
            {
                return false;
            }

            window.RetryTimestamps.Enqueue(now);
            return true;
        }
    }

    private BudgetWindow GetOrCreateWindow(string bucketKey, DateTimeOffset now)
    {
        if (_windows.TryGetValue(bucketKey, out var existing))
        {
            return existing;
        }

        if (_windows.Count >= MaxTrackedKeys)
        {
            EvictNonGlobalKeyIfAtCapacity(now);
        }

        return _windows.GetOrAdd(bucketKey, static _ => new BudgetWindow());
    }

    private void EvictNonGlobalKeyIfAtCapacity(DateTimeOffset now)
    {
        // Pass 1: Evict expired idle non-global windows first.
        foreach (var pair in _windows)
        {
            if (_windows.Count < MaxTrackedKeys)
            {
                return;
            }

            if (string.Equals(pair.Key, GlobalKey, StringComparison.Ordinal))
            {
                continue;
            }

            lock (pair.Value.LockObject)
            {
                EvictExpired(pair.Value, now);
                if (pair.Value.RequestTimestamps.Count == 0 && pair.Value.RetryTimestamps.Count == 0)
                {
                    _windows.TryRemove(KeyValuePair.Create(pair.Key, pair.Value));
                }
            }
        }

        // Pass 2: Evict remaining non-global windows if still at capacity.
        foreach (var pair in _windows)
        {
            if (_windows.Count < MaxTrackedKeys)
            {
                return;
            }

            if (!string.Equals(pair.Key, GlobalKey, StringComparison.Ordinal))
            {
                _windows.TryRemove(KeyValuePair.Create(pair.Key, pair.Value));
            }
        }
    }

    private static string NormalizeKey(string? key) =>
        string.IsNullOrWhiteSpace(key) ? GlobalKey : key;

    private static void EvictExpired(BudgetWindow window, DateTimeOffset now)
    {
        var cutoff = now.Subtract(s_windowDuration);

        while (window.RequestTimestamps.Count > 0 && window.RequestTimestamps.Peek() < cutoff)
        {
            window.RequestTimestamps.Dequeue();
        }

        while (window.RetryTimestamps.Count > 0 && window.RetryTimestamps.Peek() < cutoff)
        {
            window.RetryTimestamps.Dequeue();
        }
    }
}
