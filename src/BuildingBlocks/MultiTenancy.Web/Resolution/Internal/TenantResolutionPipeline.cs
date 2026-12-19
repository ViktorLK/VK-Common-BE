using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy.Web.Diagnostics.Internal;

namespace VK.Blocks.MultiTenancy.Web.Resolution.Internal;

/// <summary>
/// Default implementation of <see cref="IVKTenantResolutionPipeline"/>.
/// </summary>
internal sealed class TenantResolutionPipeline(
    IEnumerable<IVKTenantResolver> resolvers,
    ILogger<TenantResolutionPipeline> logger) : IVKTenantResolutionPipeline
{
    private readonly IReadOnlyList<IVKTenantResolver> _resolvers = VKGuard.NotNull(resolvers)
        .OrderBy(r => r.Order)
        .ToList();
    private readonly ILogger<TenantResolutionPipeline> _logger = VKGuard.NotNull(logger);

    /// <inheritdoc />
    public async ValueTask<VKResult<string>> ResolveAsync(
        HttpContext context,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        long startTime = Stopwatch.GetTimestamp();

        foreach (IVKTenantResolver resolver in _resolvers)
        {
            try
            {
                VKTenantResolutionResult result = await resolver.ResolveAsync(context, cancellationToken).ConfigureAwait(false);

                switch (result)
                {
                    case VKTenantResolutionResult.Resolved resolved:
                        string tenantId = resolved.TenantId;
                        _logger.LogResolverSuccess(resolver.GetType().Name, tenantId);

                        MultiTenancyDiagnostics.RecordResolutionSuccess(resolver.GetType().Name, tenantId);
                        MultiTenancyDiagnostics.RecordResolutionDuration(Stopwatch.GetElapsedTime(startTime).TotalMilliseconds);

                        return VKResult.Success(tenantId);

                    case VKTenantResolutionResult.Failed failed:
                        _logger.LogResolverSkip(resolver.GetType().Name, failed.Detail.Description ?? string.Empty);

                        MultiTenancyDiagnostics.RecordResolutionFailure(resolver.GetType().Name, failed.Detail.Type.ToString(), failed.Detail.Code);
                        MultiTenancyDiagnostics.RecordResolutionDuration(Stopwatch.GetElapsedTime(startTime).TotalMilliseconds);

                        return VKResult.Failure<string>(failed.Detail);

                    case VKTenantResolutionResult.Skipped:
                        continue;
                }
            }
            catch (Exception ex)
            {
                _logger.LogResolverError(ex, resolver.GetType().Name);
            }
        }

        _logger.LogNoResolverSuccess(context.TraceIdentifier);

        VKError error = VKMultiTenancyErrors.TenantNotFound;
        MultiTenancyDiagnostics.RecordResolutionFailure(null, error.Type.ToString(), error.Code);
        MultiTenancyDiagnostics.RecordResolutionDuration(Stopwatch.GetElapsedTime(startTime).TotalMilliseconds);

        return VKResult.Failure<string>(error);
    }
}
