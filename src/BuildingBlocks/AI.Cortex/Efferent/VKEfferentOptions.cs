using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Root configuration settings for all AI.Cortex efferent (egress &amp; output effects) features.
/// Follows BB.05, BB.07, and AP.04.
/// </summary>
[VKOptions]
public sealed partial record VKEfferentOptions : IVKToggleableBlockOptions
{
    /// <summary>
    /// Gets a value indicating whether Efferent features are enabled.
    /// Defaults to true.
    /// </summary>
    public bool Enabled { get; init; } = true;
}
