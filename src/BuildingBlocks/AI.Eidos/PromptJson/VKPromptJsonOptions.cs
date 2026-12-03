using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Options for optional Eidos PromptJson Feature slice.
/// </summary>
[VKOptions]
public sealed partial record VKPromptJsonOptions : IVKBlockOptions
{
    /// <summary>
    /// Maximum number of entries retained in bounded prompt instruction caches.
    /// </summary>
    public int MaxCacheEntries { get; init; } = 1024;
}
