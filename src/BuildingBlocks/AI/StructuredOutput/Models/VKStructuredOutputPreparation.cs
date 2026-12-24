using System;

namespace VK.Blocks.AI;

/// <summary>
/// Provider-agnostic pre-call preparation output for structured output execution.
/// Follows [AP.01] and [AP.03].
/// </summary>
public sealed record VKStructuredOutputPreparation
{
    public required VKChatArgs ProjectedChatArgs { get; init; }
    public string? HeaderPromptInstruction { get; init; }
    public string? TailPromptInstruction { get; init; }
    public Type? TargetType { get; init; }
    public object? ProviderState { get; init; }
    public Func<object, string?>? NaturalLanguageExtractor { get; init; }
}
