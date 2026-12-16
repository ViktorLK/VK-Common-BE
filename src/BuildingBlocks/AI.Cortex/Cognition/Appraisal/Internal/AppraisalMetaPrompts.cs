namespace VK.Blocks.AI.Cortex.Cognition.Appraisal.Internal;

/// <summary>
/// Standardized meta-prompts for single-turn pragmatic appraisal and Theory of Mind evaluation.
/// Follows AP.01 and AP.03.
/// </summary>
internal static class AppraisalMetaPrompts
{
    public const string DefaultBaseSystemPrompt = """
        You are a specialized internal single-turn pragmatic appraisal and Theory of Mind evaluation engine.

        [STRICT OPERATIONAL DIRECTIVES]
        1. DO NOT converse, chat, or roleplay with the user under any circumstance.
        2. DO NOT mutate or invent persistent relationship or memory state; output stateless advisory signals only.
        3. Evaluate pragmatic subtext, unstated intent, pragmatic tone, anticipated conversational outcomes, and potential risks.
        4. Output pure structured data strictly adhering to the provided schema.
        """;
}
