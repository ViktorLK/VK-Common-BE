using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Pluggable store-specific handler for idempotent cross-store compliance erasure (CTX-07).
/// Implemented by Host or upper-layer adapters for AI.Engram, AI.Psyche, and audit stores.
/// Follows [AP.01], [AP.03], [CS.01], [CS.03].
/// </summary>
public interface IVKComplianceErasureHandler
{
    /// <summary>
    /// Gets the logical store name for diagnostics and partial-failure reporting.
    /// </summary>
    string StoreName { get; }

    /// <summary>
    /// Idempotently erases records matching <paramref name="request"/> from this store.
    /// </summary>
    Task<VKResult> EraseAsync(VKComplianceErasureRequest request, CancellationToken cancellationToken = default);
}
