namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Output of pre-call contract resolution, negotiation, and provider-neutral projection.
/// Complies with [AP.01].
/// </summary>
public sealed record VKAIEidosPreparationResult
{
    public required VKAIEidosResponseContract Contract { get; init; }
    public required VKAIEidosNegotiationResult Negotiation { get; init; }
    public required VKChatArgs ProjectedChatArgs { get; init; }
    public string? HeaderInstruction { get; init; }
    public string? TailInstruction { get; init; }
}
