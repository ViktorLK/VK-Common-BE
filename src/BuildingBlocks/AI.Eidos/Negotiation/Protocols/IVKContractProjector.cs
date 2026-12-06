using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Routes a response contract to the provider-neutral projection strategy matching the negotiated expression mode.
/// </summary>
public interface IVKContractProjector
{
    VKResult<VKNegotiationProjection> Project(
        VKChatArgs chatArgs,
        VKAIEidosResponseContract contract,
        VKAIEidosExpressionMode mode);
}
