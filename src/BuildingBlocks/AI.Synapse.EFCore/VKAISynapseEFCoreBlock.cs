using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Synapse.EFCore.Capability.Internal;
using VK.Blocks.AI.Synapse.EFCore.Connection.Internal;
using VK.Blocks.AI.Synapse.EFCore.Cost.Internal;
using VK.Blocks.AI.Synapse.EFCore.Quota.Internal;
using VK.Blocks.AI.Synapse.EFCore.Security.Internal;
using VK.Blocks.Core;
using VK.Blocks.Persistence.EFCore;

namespace VK.Blocks.AI.Synapse.EFCore;

/// <summary>
/// AI.Synapse.EFCore Building Block Marker.
/// Provides EF Core-backed implementations for AI.Synapse connection storage, BYOK credential resolution,
/// cost ledger persistence, and cumulative quota tracking.
/// Follows BB.02, AP.01, AP.02.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Marker type used for dependency resolution and metadata; contains no business logic.")]
[VKBlockMarker(Dependencies = [typeof(VKAISynapseBlock), typeof(VKPersistenceEFCoreBlock)])]
public sealed partial class VKAISynapseEFCoreBlock
{
    // [SG Hook]
    static partial void RegisterBlockCustom(IVKAISynapseEFCoreBuilder builder)
    {
        var services = builder.Services;

        services.Replace(ServiceDescriptor.Singleton<IVKAIConnectionStore, AIConnectionStore>());
        services.Replace(ServiceDescriptor.Singleton<IVKAICredentialResolver, AICredentialResolver>());
        services.Replace(ServiceDescriptor.Singleton<IVKAICostLedger, AICostLedger>());
        services.Replace(ServiceDescriptor.Singleton<IVKAICumulativeQuotaStore, AICumulativeQuotaStore>());
        services.TryAddScoped<IVKAICapabilityService, AICapabilityService>();
        services.TryAddScoped<IVKAIExecutionSettingsResolver, SynapseExecutionSettingsResolver>();
    }
}
