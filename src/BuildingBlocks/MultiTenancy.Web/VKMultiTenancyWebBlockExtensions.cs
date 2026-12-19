using Microsoft.AspNetCore.Builder;
using VK.Blocks.MultiTenancy.Web.Resolution.Internal;

namespace Microsoft.AspNetCore.Builder;

/// <summary>
/// Pipeline extension methods for MultiTenancy Web Block.
/// </summary>
public static class VKMultiTenancyWebBlockExtensions
{
    /// <summary>
    /// Adds the tenant resolution middleware to the ASP.NET Core pipeline.
    /// </summary>
    public static IApplicationBuilder UseMultiTenancyBlock(this IApplicationBuilder app)
    {
        return app.UseMiddleware<TenantResolutionMiddleware>();
    }
}
