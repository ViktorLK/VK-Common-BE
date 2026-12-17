using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Options controlling read-only keyset-paginated audit queries.
/// </summary>
[VKOptions]
public sealed partial record VKAIQueryOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = true;
    public int DefaultPageSize { get; init; } = 50;
    public int MaxPageSize { get; init; } = 200;
}
