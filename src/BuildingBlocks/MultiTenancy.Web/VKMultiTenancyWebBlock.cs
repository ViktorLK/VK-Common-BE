using VK.Blocks.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.MultiTenancy.Web.Resolution.Internal;

namespace VK.Blocks.MultiTenancy.Web;

/// <summary>
/// A marker type for the VK.Blocks.MultiTenancy.Web building block.
/// This block provides ASP.NET Core specific tenant resolution and security features.
/// </summary>
[VKBlockMarker(Dependencies = [typeof(VKMultiTenancyBlock)])]
public sealed partial class VKMultiTenancyWebBlock
{

    static partial void RegisterBlockCustom(IVKMultiTenancyWebBuilder builder)
    {
        var services = builder.Services;

        // Register the resolution pipeline
        services.TryAddScoped<IVKTenantResolutionPipeline, TenantResolutionPipeline>();

        // Register all built-in tenant resolvers as enumerable scoped services
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKTenantResolver, OverrideTenantResolver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKTenantResolver, PathTenantResolver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKTenantResolver, HeaderTenantResolver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKTenantResolver, ClaimsTenantResolver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKTenantResolver, DomainTenantResolver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKTenantResolver, QueryStringTenantResolver>());
    }

}
