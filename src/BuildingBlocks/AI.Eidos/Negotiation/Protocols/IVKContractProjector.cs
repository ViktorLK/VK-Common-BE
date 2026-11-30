namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Projects a neutral response contract into provider-agnostic mode representations (neutral JSON schema or System Prompt instruction).
/// </summary>
public interface IVKContractProjector
{
    string ProjectToIntermediateRepresentation(
        VKAIEidosResponseContract contract,
        VKAIEidosExpressionMode mode);

    VKChatArgs ApplyProjection(
        VKChatArgs chatArgs,
        VKAIEidosResponseContract contract,
        VKAIEidosExpressionMode mode);

    string GetHeaderProtocolInstruction();

    string GetTailSchemaInstruction(
        VKAIEidosResponseContract contract);
}
