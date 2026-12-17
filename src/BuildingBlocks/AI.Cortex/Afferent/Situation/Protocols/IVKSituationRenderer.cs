namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Responsible for rendering situational presence into prompt instruction text.
/// Follows AP.01 and AP.03.
/// </summary>
public interface IVKSituationRenderer
{
    /// <summary>
    /// Renders the specified situational presence aggregate into prompt instruction text,
    /// or null if no temporal, client, or environmental facts are available.
    /// </summary>
    /// <param name="situation">The situational presence aggregate.</param>
    /// <returns>The rendered prompt XML instructions, or null.</returns>
    string? Render(VKSituationPresence situation);
}
