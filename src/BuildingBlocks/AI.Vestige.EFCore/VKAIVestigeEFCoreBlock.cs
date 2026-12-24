using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Vestige.EFCore.Audit.Internal;
using VK.Blocks.Core;
using VK.Blocks.Persistence.EFCore;

namespace VK.Blocks.AI.Vestige.EFCore;

/// <summary>
/// AI.Vestige.EFCore Building Block Marker.
/// Provides EF Core-backed persistence entities, configurations, and <see cref="IVKAIAuditWriter"/> / <see cref="IVKAIAuditReader"/> implementations.
/// Follows BB.02, AP.01, AP.02.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Marker type used for dependency resolution and metadata; contains no business logic.")]
[VKBlockMarker(Dependencies = [typeof(VKAIVestigeBlock), typeof(VKPersistenceEFCoreBlock)])]
public sealed partial class VKAIVestigeEFCoreBlock
{
    // [SG Hook]
    static partial void RegisterBlockCustom(IVKAIVestigeEFCoreBuilder builder)
    {
        var services = builder.Services;

        services.Replace(ServiceDescriptor.Singleton<IVKAIAuditWriter, AIAuditWriter>());
        services.Replace(ServiceDescriptor.Singleton<IVKAIAuditReader, AIAuditReader>());
    }
}
