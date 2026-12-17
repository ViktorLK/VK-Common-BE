using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Execution parameters for <see cref="IVKIntentArbiter"/>.
/// Encapsulates routing candidates and situational context.
/// Follows AP.01.
/// </summary>
public sealed record VKIntentArbiterArgs
{
    /// <summary>
    /// Gets the list of candidate intents to evaluate.
    /// </summary>
    public IReadOnlyList<VKIntent> Candidates { get; init; } = [];

    /// <summary>
    /// Gets the contextual attributes provided to assist disambiguation.
    /// </summary>
    public IDictionary<string, object> Context { get; init; } = new Dictionary<string, object>();

    /// <summary>
    /// Gets the default intent to assign if arbitration fails.
    /// </summary>
    public VKIntent DefaultIntent { get; init; } = VKIntent.Chat;
}
