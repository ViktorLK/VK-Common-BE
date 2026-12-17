using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Root configuration settings for all AI.Cortex fast semantic cognition features (Intent, Attention, Appraisal).
/// Follows BB.05, BB.07, and AP.04.
/// </summary>
[VKOptions]
public sealed partial record VKCognitionOptions : IVKToggleableBlockOptions
{
    /// <summary>
    /// Gets a value indicating whether Cognition features are enabled.
    /// Defaults to true.
    /// </summary>
    public bool Enabled { get; init; } = true;
}
