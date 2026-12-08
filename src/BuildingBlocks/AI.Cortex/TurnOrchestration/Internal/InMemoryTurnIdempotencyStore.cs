using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.TurnOrchestration.Internal;

/// <summary>
/// Bounded thread-safe in-memory fallback implementation of <see cref="IVKTurnIdempotencyStore"/> (CTX-04).
/// Uses FIFO eviction once <see cref="MaxEntries"/> is reached so single-node hosts remain memory-bounded.
/// Follows [AP.01], [ARCH-05].
/// </summary>
// [AP.01] [ARCH-05]
internal sealed class InMemoryTurnIdempotencyStore : IVKTurnIdempotencyStore
{
    internal const int MaxEntries = 4096;

    private readonly ConcurrentDictionary<string, VKChatTurnResult> _entries = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _insertionOrder = new();

    /// <inheritdoc />
    public ValueTask<VKChatTurnResult?> TryGetAsync(string turnId, CancellationToken ct = default)
    {
        VKGuard.NotNullOrWhiteSpace(turnId);
        ct.ThrowIfCancellationRequested();

        return ValueTask.FromResult(_entries.TryGetValue(turnId, out var result) ? result : null);
    }

    /// <inheritdoc />
    public ValueTask SaveAsync(string turnId, VKChatTurnResult result, CancellationToken ct = default)
    {
        VKGuard.NotNullOrWhiteSpace(turnId);
        VKGuard.NotNull(result);
        ct.ThrowIfCancellationRequested();

        if (_entries.TryAdd(turnId, result))
        {
            _insertionOrder.Enqueue(turnId);
            EvictIfNeeded();
        }

        return ValueTask.CompletedTask;
    }

    private void EvictIfNeeded()
    {
        while (_entries.Count > MaxEntries && _insertionOrder.TryDequeue(out var oldestTurnId))
        {
            _entries.TryRemove(oldestTurnId, out _);
        }
    }
}
