using VK.Blocks.Authorization;
using VK.Blocks.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.MultiTenancy.Authorization.Entitlements;

namespace VK.Blocks.MultiTenancy.Authorization;

/// <summary>
/// Marker class for the Multi-Tenancy Authorization integration block.
/// </summary>
[VKBlockMarker(Dependencies = [typeof(VKMultiTenancyBlock), typeof(VKAuthorizationBlock)])]
public sealed partial class VKMultiTenancyAuthorizationBlock
{

    static partial void RegisterBlockCustom(IVKMultiTenancyAuthorizationBuilder builder)
    {
        var services = builder.Services;

        // 4. Core Services
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAuthorizationHandler, TenantFeatureAuthorizationHandler>());
    }

}
