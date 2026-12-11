using System;
using System.Collections.Concurrent;

namespace VK.Blocks.AI.Synapse.Routing.Internal;

/// <summary>
/// Tracks in-flight routed attempt leases by reservation identifier so un-observed leases
/// can synchronously release half-open circuit probes and pre-reserved token budgets on disposal.
/// </summary>
// [AP.01]
internal sealed class InFlightAttemptRegistry
{
    private readonly ConcurrentDictionary<string, Action> _markObservedCallbacks = new(StringComparer.Ordinal);

    public void Register(string reservationId, Action onObserved)
    {
        if (string.IsNullOrWhiteSpace(reservationId))
        {
            return;
        }

        _markObservedCallbacks[reservationId] = onObserved;
    }

    public void MarkObserved(string? reservationId)
    {
        if (!string.IsNullOrWhiteSpace(reservationId) &&
            _markObservedCallbacks.TryRemove(reservationId, out Action? onObserved))
        {
            onObserved();
        }
    }

    public void Unregister(string? reservationId)
    {
        if (!string.IsNullOrWhiteSpace(reservationId))
        {
            _markObservedCallbacks.TryRemove(reservationId, out _);
        }
    }
}
