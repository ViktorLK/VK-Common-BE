namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Advisory recovery actions produced by <see cref="IVKMaterializationRetryPolicy"/> for explicit caller handling.
/// </summary>
public enum VKMaterializationRetryAction : byte
{
    /// <summary>
    /// No recovery action needed (validation succeeded).
    /// </summary>
    None = 0,

    /// <summary>
    /// Advisory decision providing a corrective prompt for an explicit upstream caller retry within the same expression mode.
    /// </summary>
    PromptSelfHealing = 1,

    /// <summary>
    /// Abort recovery and return structured validation failure.
    /// </summary>
    Abort = 2
}

/// <summary>
/// Advisory evaluation decision returned by <see cref="IVKMaterializationRetryPolicy"/>.
/// Complies with [AP.01].
/// </summary>
public sealed record VKMaterializationRetryDecision // [AP.01]
{
    public required VKMaterializationRetryAction Action { get; init; }
    public VKAIEidosExpressionMode TargetMode { get; init; }
    public string? CorrectivePrompt { get; init; }
    public string? Reason { get; init; }
}
