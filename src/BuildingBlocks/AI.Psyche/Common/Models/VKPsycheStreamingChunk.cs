using System.Collections.Generic;

namespace VK.Blocks.AI.Psyche;

/// <summary>
/// Represents a streaming chunk produced by <see cref="IVKPsychePipeline.ExecuteStreamingAsync"/>.
/// Follows AP.01 (sealed record) and AP.03 (flat root namespace with VK prefix).
/// </summary>
public sealed record VKPsycheStreamingChunk
{
    /// <summary>
    /// Gets the incremental assistant text delta.
    /// </summary>
    public string Delta { get; init; } = string.Empty;

    /// <summary>
    /// Gets the incremental reasoning/thinking delta, if provided by the model.
    /// </summary>
    public string? ReasoningDelta { get; init; }

    /// <summary>
    /// Gets the message role (typically <see cref="VKChatRole.Assistant"/>).
    /// </summary>
    public VKChatRole Role { get; init; } = VKChatRole.Assistant;

    /// <summary>
    /// Gets the identifier of the model that generated this chunk.
    /// </summary>
    public string? ModelId { get; init; }

    /// <summary>
    /// Gets a value indicating whether this is the terminal chunk of the pipeline stream.
    /// </summary>
    public bool IsFinal { get; init; }

    /// <summary>
    /// Gets the aggregated token usage (populated on the final chunk when reported by the engine).
    /// </summary>
    public VKAITokenUsage? Usage { get; init; }

    /// <summary>
    /// Gets optional chunk metadata.
    /// </summary>
    public IDictionary<string, object?>? Metadata { get; init; }

    /// <summary>
    /// Gets the complete <see cref="VKPsycheResponse"/> (populated only on the final chunk after After stages complete).
    /// </summary>
    public VKPsycheResponse? FinalResponse { get; init; }
}
