using System.Collections.Generic;

namespace VK.Blocks.AI;

/// <summary>
/// Represents a batch request to evaluate one or more decision questions against shared context input.
/// </summary>
public sealed record VKDecisionRequest
{
    /// <summary>
    /// Gets the shared text input to evaluate against all <see cref="Questions"/>.
    /// </summary>
    public required string Input { get; init; }

    /// <summary>
    /// Gets the questions to evaluate in a single pass.
    /// </summary>
    public required IReadOnlyList<VKDecisionQuestion> Questions { get; init; }

    /// <summary>
    /// Gets the optional explicit route candidate resolved by Synapse for this request.
    /// </summary>
    public VKAIRouteCandidate? Candidate { get; init; }

    /// <summary>
    /// Gets the optional scope key for credential resolution.
    /// </summary>
    public VKAIScopeKey? ScopeKey { get; init; }

    /// <summary>
    /// Gets the optional provider configuration key in <c>VKAIMEAIOptions.ProviderSettings</c>.
    /// </summary>
    public string? ProviderKey { get; init; }

    /// <summary>
    /// Gets the optional explicit model identifier override.
    /// </summary>
    public string? ModelId { get; init; }
}
