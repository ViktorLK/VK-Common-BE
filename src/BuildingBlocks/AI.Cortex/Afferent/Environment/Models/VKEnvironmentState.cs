namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Represents the captured state of the user's environment.
/// </summary>
public sealed record VKEnvironmentState(
    string ActiveWindowTitle,
    string ScreenOcrText,
    string ClipboardContent);
