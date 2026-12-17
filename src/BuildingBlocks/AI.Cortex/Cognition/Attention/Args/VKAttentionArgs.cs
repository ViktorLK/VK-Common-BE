using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Request-scoped arguments for <see cref="IVKAttentionFilter"/> and <see cref="VKAttentionOptions"/>.
/// Follows AP.01 and AP.05.
/// </summary>
public sealed partial record VKAttentionArgs
{
    /// <summary>
    /// Gets optional additional attention candidates supplied by the caller.
    /// </summary>
    public IReadOnlyList<VKAttentionItem>? AdditionalCandidates { get; init; }
}
