using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Coordinates idempotent compliance erasure across all registered <see cref="IVKComplianceErasureHandler"/> stores (CTX-07).
/// Follows [AP.01], [AP.03], [CS.01], [CS.03].
/// </summary>
public interface IVKCrossStoreErasureCoordinator
{
    /// <summary>
    /// Executes compliance erasure across all registered store handlers.
    /// Returns <see cref="VKCortexErrors.ErasureIncomplete"/> if any handler fails so callers can safely replay.
    /// </summary>
    Task<VKResult> EraseAsync(VKComplianceErasureRequest request, CancellationToken cancellationToken = default);
}
