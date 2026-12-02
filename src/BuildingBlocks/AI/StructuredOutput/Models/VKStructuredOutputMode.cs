namespace VK.Blocks.AI;

/// <summary>
/// Consumer-specified structured output expression mode.
/// </summary>
public enum VKStructuredOutputMode : byte
{
    /// <summary>
    /// Use native provider structured JSON schema output.
    /// </summary>
    StructuredOutput = 0,

    /// <summary>
    /// Inject JSON schema and protocol instructions into prompt messages.
    /// </summary>
    PromptJson = 1
}
