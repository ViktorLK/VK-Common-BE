using VK.Blocks.Core;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace VK.Blocks.MultiTenancy.Http;

/// <summary>
/// Marker class for the Multi-Tenancy HTTP integration block.
/// </summary>
[VKBlockMarker(Dependencies = [typeof(VKMultiTenancyBlock)])]
public sealed partial class VKMultiTenancyHttpBlock
{

    static partial void RegisterBlockCustom(IVKMultiTenancyHttpBuilder builder)
    {
        // 4. Core Services
        builder.Services.TryAddTransient<VKTenantHeaderDelegatingHandler>();
    }

}
