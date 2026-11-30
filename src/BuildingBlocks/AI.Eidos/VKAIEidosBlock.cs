using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Eidos.Materialization.Internal;
using VK.Blocks.AI.Eidos.Negotiation.Internal;
using VK.Blocks.AI.Eidos.Schema.Internal;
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

        // Ensure standalone IVKOutputContractOrchestrator dependencies are satisfied even if individual features are not explicitly invoked (ARCH-08).
        services.TryAddSingleton<IVKSchemaFactory, DefaultSchemaFactory>();
        services.TryAddSingleton<IVKSchemaResolver, DefaultSchemaResolver>();
        services.TryAddSingleton<IVKContractNegotiator, DefaultContractNegotiator>();
        services.TryAddSingleton<IVKProviderCapabilityDetector, DefaultProviderCapabilityDetector>();
        services.TryAddSingleton<IVKContractProjector, DefaultContractProjector>();
        services.TryAddSingleton<IVKMaterializationValidator, DefaultMaterializationValidator>();
        services.TryAddSingleton<IVKMaterializationBinder, DefaultMaterializationBinder>();
        services.TryAddSingleton<IVKMaterializationRepairService, DefaultMaterializationRepairService>();
        services.TryAddSingleton<IVKMaterializationRetryPolicy, DefaultMaterializationRetryPolicy>();
        services.TryAddSingleton<IVKOutputContractOrchestrator, DefaultOutputContractOrchestrator>();

        services.TryReplaceFallbackStructuredOutputProcessor<EidosStructuredOutputProcessor>();
    }
}
