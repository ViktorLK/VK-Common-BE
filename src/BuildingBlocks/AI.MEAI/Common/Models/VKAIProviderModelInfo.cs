using System.Collections.Generic;

namespace VK.Blocks.AI.MEAI;

/// <summary>
/// Represents a model discovered dynamically from an AI provider endpoint.
/// </summary>
public sealed record VKAIProviderModelInfo
{
    /// <summary>
    /// Gets the provider-native model identifier (normalized without vendor path prefixes such as <c>models/</c>).
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets an optional human-readable display name reported by the provider.
    /// </summary>
    public string? DisplayName { get; init; }

    /// <summary>
    /// Gets the AI provider platform that reported this model.
    /// </summary>
    public required VKAIProviderType Provider { get; init; }

    /// <summary>
    /// Gets normalized capability tags supported by this model (for example: <c>chat</c>, <c>embedding</c>, <c>stt</c>, <c>tts</c>, <c>image</c>).
    /// </summary>
    public IReadOnlyList<string> Capabilities { get; init; } = [];

    /// <summary>
    /// Gets the maximum input token limit when reported by the provider.
    /// </summary>
    public int? InputTokenLimit { get; init; }

    /// <summary>
    /// Gets the maximum output token limit when reported by the provider.
    /// </summary>
    public int? OutputTokenLimit { get; init; }

    /// <summary>
    /// Gets the owner or model family reported by the provider (for example, OpenAI <c>owned_by</c> or Ollama <c>details.family</c>).
    /// </summary>
    public string? OwnedBy { get; init; }
}
