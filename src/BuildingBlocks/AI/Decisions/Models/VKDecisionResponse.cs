using System.Collections.Generic;

namespace VK.Blocks.AI;

/// <summary>
/// Represents the batch response returned by <see cref="IVKDecisionEngine"/>.
/// </summary>
public sealed record VKDecisionResponse
{
    /// <summary>
    /// Gets the evaluated answers keyed by <see cref="VKDecisionQuestion.Name"/>.
    /// </summary>
    public required IReadOnlyDictionary<string, VKDecisionAnswer> Answers { get; init; }

    /// <summary>
    /// Gets the resolved model identifier used for evaluation, if known.
    /// </summary>
    public string? ModelId { get; init; }

    /// <summary>
    /// Gets the token usage reported by the provider, if available.
    /// </summary>
    public VKAITokenUsage? Usage { get; init; }
}
