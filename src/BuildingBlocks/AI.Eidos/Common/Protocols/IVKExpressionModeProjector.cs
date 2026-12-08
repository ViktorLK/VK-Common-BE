namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Strategy contract for projecting a response contract into a specific expression mode representation.
/// Registered as a keyed singleton per <see cref="VKAIEidosExpressionMode"/>.
/// </summary>
public interface IVKExpressionModeProjector
{
    VKAIEidosExpressionMode Mode { get; }

    VKNegotiationProjection Project(VKChatArgs chatArgs, VKAIEidosResponseContract contract);
}
