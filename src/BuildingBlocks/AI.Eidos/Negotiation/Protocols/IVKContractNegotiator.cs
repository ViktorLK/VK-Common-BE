using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Negotiation protocol selecting expression mode (Structured Output / Prompt JSON) before call.
/// </summary>
public interface IVKContractNegotiator
{
    VKResult<VKNegotiationResult> Negotiate(
        VKAIEidosResponseContract contract,
        VKNegotiationCapabilities capabilities,
        VKAIEidosExpressionMode? preferredMode = null);
}
