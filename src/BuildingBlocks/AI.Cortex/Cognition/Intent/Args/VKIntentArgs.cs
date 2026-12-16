using System;
using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Request-scoped arguments for <see cref="IVKIntentRouter"/> and <see cref="VKIntentOptions"/>.
/// Follows AP.01 and AP.05.
/// </summary>
public sealed partial record VKIntentArgs
{
    /// <summary>
    /// Gets optional recent conversation turns supplied by the caller or Psyche Echoes.
    /// </summary>
    public IReadOnlyList<VKChatMessage>? RecentHistory { get; init; }

    /// <summary>
    /// Gets optional chat execution arguments (e.g., RoutingProfile, ScopeKey, CorrelationTags) forwarded to the LLM call.
    /// </summary>
    public VKChatArgs? ChatArgs { get; init; }

    /// <summary>
    /// Gets the optional remaining turn deadline from which <see cref="VKIntentOptions.BudgetShare"/> is carved.
    /// </summary>
    public TimeSpan? RemainingTurnDeadline { get; init; }

    /// <summary>
    /// Gets deterministic role values already resolved upstream (e.g., by Ingress command parsing) to skip redundant evaluation.
    /// </summary>
    public IReadOnlyDictionary<VKIntentRole, object>? PreResolvedRoles { get; init; }

    /// <summary>
    /// Gets an optional lightweight context hint appended to shared triage input (e.g., active mode or previous turn hint).
    /// </summary>
    public string? ContextHint { get; init; }
}
