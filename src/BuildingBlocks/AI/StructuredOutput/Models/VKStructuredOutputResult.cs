namespace VK.Blocks.AI;

/// <summary>
/// Provider-agnostic post-call materialization result carrying the structured model envelope
/// and optional natural language projection.
/// Follows [AP.01] and [AP.03].
/// </summary>
public sealed record VKStructuredOutputResult
{
    public required IVKStructuredModelEnvelope Envelope { get; init; }
    public string? RawJson { get; init; }
    public string? NaturalLanguageContent { get; init; }
}
