using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Request-scoped arguments for <see cref="IVKAppraisalEngine"/> and <see cref="VKAppraisalOptions"/>.
/// Follows AP.01 and AP.05.
/// </summary>
public sealed partial record VKAppraisalArgs
{
    /// <summary>
    /// Gets optional recent conversation turns supplied by the caller or Psyche Echoes.
    /// </summary>
    public IReadOnlyList<VKChatMessage>? RecentHistory { get; init; }

    /// <summary>
    /// Gets optional chat execution arguments (e.g., RoutingProfile, ScopeKey, CorrelationTags) forwarded to the LLM call.
    /// </summary>
    public VKChatArgs? ChatArgs { get; init; }
}
