using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Common.Shared;

/// <summary>
/// Thread-safe, bounded O(1) LRU cache with optional eviction callback ([AP.01], [CS.04]).
/// </summary>
internal sealed class BoundedLruCache<TKey, TValue>
    where TKey : class
{
    private readonly int _capacity;
    private readonly Lock _sync = new();
    private readonly Dictionary<TKey, LinkedListNode<CacheEntry>> _map;
    private readonly LinkedList<CacheEntry> _lruList = new();
    private readonly Action<TValue>? _onEvict;

    public BoundedLruCache(
        int capacity,
        IEqualityComparer<TKey>? comparer = null,
        Action<TValue>? onEvict = null)
    {
        if (capacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Cache capacity must be at least 1.");
        }

        _capacity = capacity;
        _map = new Dictionary<TKey, LinkedListNode<CacheEntry>>(comparer);
        _onEvict = onEvict;
    }

    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        VKGuard.NotNull(key);

        lock (_sync)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _lruList.Remove(node);
                _lruList.AddFirst(node);
                value = node.Value.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    public bool TryAdd(TKey key, TValue value, out TValue existingOrAdded)
    {
        VKGuard.NotNull(key);

        TValue? evictedValue = default;
        bool hasEvicted = false;

        lock (_sync)
        {
            if (_map.TryGetValue(key, out var existingNode))
            {
                _lruList.Remove(existingNode);
                _lruList.AddFirst(existingNode);
                existingOrAdded = existingNode.Value.Value;
                return false;
            }

            if (_map.Count >= _capacity && _lruList.Last is { } tail)
            {
                _lruList.RemoveLast();
                _map.Remove(tail.Value.Key);
                evictedValue = tail.Value.Value;
                hasEvicted = true;
            }

            var entry = new CacheEntry(key, value);
            var newNode = new LinkedListNode<CacheEntry>(entry);
            _lruList.AddFirst(newNode);
            _map[key] = newNode;
            existingOrAdded = value;
        }

        if (hasEvicted && _onEvict is not null)
        {
            _onEvict(evictedValue!);
        }

        return true;
    }

    public List<TValue> Drain()
    {
        lock (_sync)
        {
            var values = new List<TValue>(_map.Count);
            foreach (var node in _lruList)
            {
                values.Add(node.Value);
            }

            _map.Clear();
            _lruList.Clear();
            return values;
        }
    }

    private readonly record struct CacheEntry(TKey Key, TValue Value);
}
