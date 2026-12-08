using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Immutable request identifying the subject scope for idempotent cross-store compliance erasure (CTX-07).
/// Follows [AP.01], [FS-04].
/// </summary>
public sealed record VKComplianceErasureRequest
{
    /// <summary>
    /// Gets the tenant identifier scoping the erasure operation.
    /// </summary>
    public required VKTenantId TenantId { get; init; }

    /// <summary>
    /// Gets the optional user identifier whose AI memory, conversation history, and audit records should be erased.
    /// </summary>
    public VKUserId? UserId { get; init; }

    /// <summary>
    /// Gets the optional session identifier restricting erasure to a specific session.
    /// </summary>
    public VKSessionId? SessionId { get; init; }

    /// <summary>
    /// Gets the optional correlation trace identifier for audit diagnostics.
    /// </summary>
    public string? TraceId { get; init; }
}
