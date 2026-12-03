namespace VK.Blocks.AI.Eidos.PromptJson.Internal;

internal static class PromptJsonConstants
{
    public const string ResponseFormatHeader = "[Response Format Requirement]";
    public const string StrictJsonProtocolContent = "[EIDOS_STRICT_JSON_PROTOCOL]\nYou are operating in STRICT JSON execution mode. Your sole response medium is raw, parseable JSON. Do NOT include markdown code blocks, conversational filler, greetings, or explanations.";
}
