using System;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Preset scenario-based deadline-only resilience profiles for AI turn orchestration (OWN-TURN-TIME).
/// Turn orchestration owns only the outer turn-level total deadline; per-attempt retries and provider-scoped
/// circuit breaking are owned by lower transport and routing layers.
/// Follows [AP.01] and [AP.06].
/// </summary>
public static class VKCortexResilienceProfiles
{
    /// <summary>
    /// Default deadline-only profile for standard LLM chat completions (OWN-TURN-TIME):
    /// 30-second total turn deadline, with no turn-level retry and no global circuit breaker.
    /// </summary>
    public static VKStepResiliencePolicy ChatCompletionProfile { get; } = CreateChatProfile();

    /// <summary>
    /// Creates a deadline-only resilience profile for standard LLM chat completions with an optional custom turn deadline
    /// (OWN-TURN-TIME; no turn-level retry and no global circuit breaker).
    /// </summary>
    public static VKStepResiliencePolicy CreateChatProfile(TimeSpan? timeout = null)
    {
        return VKStepResiliencePolicy.None
            .WithRetry(null)
            .WithProfile(CortexConstants.Resilience.ChatCompletionProfile)
            .WithTimeout(timeout ?? CortexConstants.Resilience.DefaultChatTimeout);
    }

    /// <summary>
    /// Deadline-only profile for fast tool calls or small embeddings (OWN-TURN-TIME):
    /// 10-second turn-level timeout budget, with no turn-level retry and no global circuit breaker.
    /// </summary>
    public static VKStepResiliencePolicy FastToolCallProfile { get; } = VKStepResiliencePolicy.None
        .WithRetry(null)
        .WithProfile(CortexConstants.Resilience.FastToolCallProfile)
        .WithTimeout(CortexConstants.Resilience.DefaultFastToolTimeout);
}
