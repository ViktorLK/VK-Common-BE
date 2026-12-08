using VK.Blocks.AI.Psyche;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Represents a streaming chunk produced by <see cref="IVKChatTurnOrchestrator.ProcessTurnStreamingAsync"/>.
/// Follows AP.01 (sealed record) and AP.03 (flat root namespace with VK prefix).
/// </summary>
public sealed record VKChatTurnStreamingChunk
{
    /// <summary>
    /// Gets the incremental assistant text delta.
    /// </summary>
    public string Delta { get; init; } = string.Empty;

    /// <summary>
    /// Gets the incremental reasoning/thinking delta, if provided.
    /// </summary>
    public string? ReasoningDelta { get; init; }

    /// <summary>
    /// Gets the session identifier for this dialogue turn.
    /// </summary>
    public required VKSessionId SessionId { get; init; }

    /// <summary>
    /// Gets the trace identifier correlating this execution turn.
    /// </summary>
    public required string TraceId { get; init; }

    /// <summary>
    /// Gets the model identifier that generated this chunk.
    /// </summary>
    public string? ModelId { get; init; }

    /// <summary>
    /// Gets a value indicating whether this is the final chunk of the turn stream.
    /// </summary>
    public bool IsFinal { get; init; }

    /// <summary>
    /// Gets the complete <see cref="VKChatTurnResult"/> (populated only on the final chunk).
    /// </summary>
    public VKChatTurnResult? FinalResult { get; init; }
}
