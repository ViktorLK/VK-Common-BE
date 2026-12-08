using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Options for Compliance Erasure slice (CTX-07).
/// Follows [BB.05].
/// </summary>
[VKOptions]
public sealed partial record VKComplianceErasureOptions : IVKToggleableBlockOptions
{
    /// <summary>
    /// Gets a value indicating whether Cross-Store Compliance Erasure is enabled.
    /// </summary>
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether erasure continues invoking remaining store handlers when one fails,
    /// before returning <see cref="VKCortexErrors.ErasureIncomplete"/>.
    /// </summary>
    public bool ContinueOnStoreFailure { get; init; } = true;
}
