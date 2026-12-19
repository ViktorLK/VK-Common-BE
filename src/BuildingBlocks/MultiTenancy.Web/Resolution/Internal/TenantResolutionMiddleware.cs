using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.MultiTenancy.Web.Diagnostics.Internal;

namespace VK.Blocks.MultiTenancy.Web.Resolution.Internal;

/// <summary>
/// Orchestrates the tenant resolution process for each request.
/// </summary>
internal sealed class TenantResolutionMiddleware(
    RequestDelegate next,
    ILogger<TenantResolutionMiddleware> logger,
    VKMultiTenancyOptions options)
{
    private readonly RequestDelegate _next = VKGuard.NotNull(next);
    private readonly ILogger<TenantResolutionMiddleware> _logger = VKGuard.NotNull(logger);
    private readonly VKMultiTenancyOptions _options = VKGuard.NotNull(options);

    public async Task InvokeAsync(
        HttpContext context,
        IVKAmbientContextAccessor ambientAccessor,
        IVKTenantResolutionPipeline pipeline)
    {
        VKGuard.NotNull(context);
        VKGuard.NotNull(ambientAccessor);
        VKGuard.NotNull(pipeline);

        _logger.LogMiddlewareExecuting(context.TraceIdentifier);

        VKResult<string> result = await pipeline.ResolveAsync(context, context.RequestAborted).ConfigureAwait(false);

        if (result.IsSuccess)
        {
            string tenantId = result.Value!;

            if (!VKTenantId.TryParse(tenantId, null, out var parsedTenantId) || tenantId.Length > 64 || !IsValidTenantId(tenantId))
            {
                _logger.LogInvalidTenantId(tenantId, context.TraceIdentifier);

                if (_options.RequireTenant)
                {
                    await WriteErrorResponseAsync(context, VKMultiTenancyErrors.InvalidTenantId).ConfigureAwait(false);
                    return;
                }
            }
            else
            {
                var tenant = VKTenantInfo.Create(parsedTenantId, parsedTenantId.ToString());

                // Zero Visibility Injection: Add TenantId claim for authorization modules
                if (context.User.Identity is ClaimsIdentity identity && identity.IsAuthenticated)
                {
                    if (!context.User.HasClaim(c => c.Type == VKClaimConstants.TenantId))
                    {
                        identity.AddClaim(new Claim(VKClaimConstants.TenantId, tenantId));
                    }
                }

                _logger.LogTenantResolved(tenantId, context.TraceIdentifier);

                using (ambientAccessor.BeginScope(tenant))
                {
                    await _next(context).ConfigureAwait(false);
                    return;
                }
            }
        }
        else
        {
            _logger.LogTenantResolutionFailed(result.FirstError.Description, context.TraceIdentifier);

            if (_options.RequireTenant)
            {
                await WriteErrorResponseAsync(context, result.FirstError).ConfigureAwait(false);
                return;
            }
        }

        await _next(context).ConfigureAwait(false);
    }

    private static bool IsValidTenantId(string tenantId)
    {
        ReadOnlySpan<char> span = tenantId.AsSpan();
        if (span.IsEmpty)
        {
            return false;
        }

        foreach (char c in span)
        {
            if (!char.IsLetterOrDigit(c) && c != '-' && c != '_')
            {
                return false;
            }
        }

        return true;
    }

    private static async Task WriteErrorResponseAsync(HttpContext context, VKError error)
    {
        int statusCode = error.Type switch
        {
            VKErrorType.Validation => StatusCodes.Status400BadRequest,
            VKErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status401Unauthorized
        };

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";

        var problemDetails = new ProblemDetails
        {
            Type = MultiTenancyResolutionConstants.ProblemDetailsType,
            Title = MultiTenancyResolutionConstants.ProblemDetailsTitle,
            Status = statusCode,
            Detail = error.Description,
            Instance = context.Request.Path
        };

        problemDetails.Extensions.Add("code", error.Code);
        problemDetails.Extensions.Add("traceId", context.TraceIdentifier);

        await context.Response.WriteAsJsonAsync(problemDetails).ConfigureAwait(false);
    }
}
