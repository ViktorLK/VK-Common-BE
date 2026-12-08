using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Architectural Marker for VK.Blocks.AI.Eidos BuildingBlock.
/// Governed by [BB.02] Marker Pattern &amp; [BB.03] Custom Hooks.
/// </summary>
[VKBlockMarker(Dependencies = [typeof(VKAIBlock)])]
public sealed partial class VKAIEidosBlock
{
    static partial void RegisterBlockCustom(IVKAIEidosBuilder builder)
    {
        var services = builder.Services;

        // Register only block-level orchestration and the VK.Blocks.AI seam; slice services are registered explicitly by Features (BB.06 / ARCH-08).
        services.TryAddSingleton<IVKOutputContractOrchestrator, DefaultOutputContractOrchestrator>();
        services.TryReplaceFallbackStructuredOutputProcessor<EidosStructuredOutputProcessor>();
        builder.AddVKAIEidosDefaultFeatures();
    }
}
