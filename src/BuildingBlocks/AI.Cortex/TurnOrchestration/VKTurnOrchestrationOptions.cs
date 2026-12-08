using System;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Options for Turn Orchestration slice.
/// Follows [BB.05].
/// </summary>
[VKOptions]
public sealed partial record VKTurnOrchestrationOptions : IVKToggleableBlockOptions
{
    /// <summary>
    /// Gets a value indicating whether Turn Orchestration is enabled.
    /// </summary>
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Gets the optional custom turn-level total deadline for dialogue turns (OWN-TURN-TIME).
    /// If null, defaults to <see cref="VKAIOptions.TurnDeadline"/> (30s).
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>
    /// Gets a value indicating whether a no-op <see cref="IVKResilienceExecutor"/> is permitted at startup.
    /// Defaults to false so missing resilience wiring fails fast per [AP.06].
    /// </summary>
    public bool AllowNoOpResilience { get; init; } = false;

    /// <summary>
    /// Gets a value indicating whether structured output preparation and materialization are enabled for Psyche turns.
    /// Defaults to true ([AIB-07]).
    /// </summary>
    public bool EnableStructuredOutput { get; init; } = true;
}
