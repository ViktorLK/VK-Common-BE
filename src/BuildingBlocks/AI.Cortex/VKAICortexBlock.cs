using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Architectural Marker for VK.Blocks.AI.Cortex BuildingBlock.
/// Governed by [BB.02] Marker Pattern &amp; [BB.03] Dependency declarations.
/// </summary>
// [BB.02] [BB.03]
[VKBlockMarker(Dependencies = [typeof(VKAIPsycheBlock), typeof(VKResilienceBlock)])]
public sealed partial class VKAICortexBlock
{
    // [SG Hook]
    static partial void RegisterBlockCustom(IVKAICortexBuilder builder) => builder.AddVKAICortexDefaultFeatures();
}
