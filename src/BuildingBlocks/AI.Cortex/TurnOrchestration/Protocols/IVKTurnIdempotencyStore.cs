using System.Threading;
using System.Threading.Tasks;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Idempotency store for single-turn execution results keyed by deterministic <c>TurnId</c> (CTX-04).
/// Follows [AP.01], [AP.03], [CS.03].
/// </summary>
public interface IVKTurnIdempotencyStore
{
    /// <summary>
    /// Attempts to retrieve a previously completed turn result for the specified <paramref name="turnId"/>.
    /// </summary>
    ValueTask<VKChatTurnResult?> TryGetAsync(string turnId, CancellationToken ct = default);

    /// <summary>
    /// Persists a completed turn result keyed by <paramref name="turnId"/> for idempotent replay.
    /// </summary>
    ValueTask SaveAsync(string turnId, VKChatTurnResult result, CancellationToken ct = default);
}
