using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Thread-safe bounded LRU cache protecting against unbounded memory growth and eviction races ([DNA-05], [EID-08]).
/// </summary>
internal sealed class BoundedCache<TKey, TValue> where TKey : notnull
{
    private readonly int _maxEntries;
    private readonly Lock _gate = new();
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> _entries;
    private readonly LinkedList<(TKey Key, TValue Value)> _order = new();

    public BoundedCache(int maxEntries, IEqualityComparer<TKey>? comparer = null)
    {
        _maxEntries = Math.Max(1, maxEntries);
        _entries = new Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>>(comparer);
    }

    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var node))
            {
                _order.Remove(node);
                _order.AddLast(node);
                value = node.Value.Value;
                return true;
            }

            value = default;
            return false;
        }
    }

    public void Set(TKey key, TValue value)
    {
        lock (_gate)
        {
            SetCore(key, value);
        }
    }

    public TValue GetOrAdd(TKey key, Func<TKey, TValue> factory)
    {
        VKGuard.NotNull(factory);

        if (TryGetValue(key, out var existing))
        {
            return existing;
        }

        var created = factory(key);
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var node))
            {
                _order.Remove(node);
                _order.AddLast(node);
                return node.Value.Value;
            }

            SetCore(key, created);
            return created;
        }
    }

    private void SetCore(TKey key, TValue value)
    {
        if (_entries.TryGetValue(key, out var existing))
        {
            existing.Value = (key, value);
            _order.Remove(existing);
            _order.AddLast(existing);
            return;
        }

        var node = new LinkedListNode<(TKey Key, TValue Value)>((key, value));
        _order.AddLast(node);
        _entries[key] = node;

        while (_entries.Count > _maxEntries && _order.First is { } oldest)
        {
            _order.RemoveFirst();
            _entries.Remove(oldest.Value.Key);
        }
    }
}
