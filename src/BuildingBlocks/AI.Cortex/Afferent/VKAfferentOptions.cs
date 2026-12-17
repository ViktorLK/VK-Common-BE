using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Root configuration settings for all AI.Cortex afferent (ingress &amp; perception) features.
/// Follows BB.05, BB.07, and AP.04.
/// </summary>
[VKOptions]
public sealed partial record VKAfferentOptions : IVKToggleableBlockOptions
{
    /// <summary>
    /// Gets a value indicating whether Afferent features are enabled.
    /// Defaults to true.
    /// </summary>
    public bool Enabled { get; init; } = true;
}
