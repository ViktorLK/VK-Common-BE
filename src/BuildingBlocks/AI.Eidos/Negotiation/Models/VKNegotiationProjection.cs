namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Provider-neutral projection output for a negotiated expression mode.
/// Complies with [AP.01].
/// </summary>
public sealed record VKNegotiationProjection
{
    public required VKChatArgs ProjectedChatArgs { get; init; }
    public string? HeaderInstruction { get; init; }
    public string? TailInstruction { get; init; }
}
