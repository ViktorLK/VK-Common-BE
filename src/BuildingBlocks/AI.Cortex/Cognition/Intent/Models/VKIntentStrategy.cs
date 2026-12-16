namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Explicit execution strategy for closed-set intent triage questions.
/// Explicitly declared underlying type : byte per AP.01 and VK1102.
/// </summary>
public enum VKIntentStrategy : byte
{
    /// <summary>
    /// Uses <see cref="IVKStructuredOutputProcessor"/> (or native structured output) for intent evaluation.
    /// </summary>
    StructuredOutput = 0,

    /// <summary>
    /// Uses a low-latency <c>Decisions</c> API port when supported by the selected model.
    /// </summary>
    Decisions = 1
}
