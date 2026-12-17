using VK.Blocks.AI.Vestige.Capture.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Architectural Marker for VK.Blocks.AI.Vestige BuildingBlock.
/// Governed by [BB.02] Marker Pattern &amp; [BB.03] Custom Hooks.
/// </summary>
[VKBlockMarker(Dependencies = [typeof(VKAIBlock)])]
public sealed partial class VKAIVestigeBlock
{
    static partial void RegisterBlockCustom(IVKAIVestigeBuilder builder)
    {
        builder.Services.TryReplaceFallbackAIAuditSink<VestigeAuditSink>();
    }
}
