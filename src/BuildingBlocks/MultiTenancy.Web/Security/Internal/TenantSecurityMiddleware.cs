using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy.Web.Diagnostics.Internal;
using VK.Blocks.MultiTenancy.Web.Resolution.Internal;

namespace VK.Blocks.MultiTenancy.Web.Security.Internal;

/// <summary>
/// Security middleware that validates the legitimacy of tenant impersonation.
/// It MUST be placed after the authentication middleware in the pipeline.
/// </summary>
internal sealed class TenantSecurityMiddleware(RequestDelegate next, ILogger<TenantSecurityMiddleware> logger)
{
    private readonly RequestDelegate _next = VKGuard.NotNull(next);
    private readonly ILogger<TenantSecurityMiddleware> _logger = VKGuard.NotNull(logger);

    public async Task InvokeAsync(HttpContext context)
    {
        VKGuard.NotNull(context);

        // 1. Check if the tenant was resolved via an override (God Mode)
        if (context.Items.TryGetValue(MultiTenancyResolutionConstants.TenantSource, out object? source) &&
            MultiTenancyResolutionConstants.ImpersonationSource.Equals(source))
        {
            // 2. Validate Authentication
            if (context.User.Identity?.IsAuthenticated != true)
            {
                _logger.LogAnonymousImpersonationBlocked(context.TraceIdentifier);
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            // 3. Validate Roles
            // Note: We resolve options inside InvokeAsync to ensure we respect live config changes.
            VKMultiTenancyOptions options = context.RequestServices.GetRequiredService<VKMultiTenancyOptions>();

            if (!context.User.IsInRole(options.SuperAdminRole))
            {
                _logger.LogUnauthorizedImpersonationBlocked(
                    context.User.Identity.Name ?? "Unknown",
                    context.TraceIdentifier);

                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            _logger.LogAdministrativeImpersonationGranted(
                context.User.Identity.Name ?? "Unknown",
                context.TraceIdentifier);
        }

        await _next(context).ConfigureAwait(false);
    }
}
