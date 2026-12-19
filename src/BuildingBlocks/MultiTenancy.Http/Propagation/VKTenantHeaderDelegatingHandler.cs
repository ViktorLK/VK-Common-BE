using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy.Http.Diagnostics.Internal;

namespace VK.Blocks.MultiTenancy.Http;

/// <summary>
/// A delegating handler that automatically propagates the current tenant ID 
/// to outgoing HTTP requests via a configurable header.
/// </summary>
public sealed class VKTenantHeaderDelegatingHandler(
    IVKTenantContext tenantContext,
    VKMultiTenancyHttpOptions options,
    ILogger<VKTenantHeaderDelegatingHandler> logger) : DelegatingHandler
{
    private readonly IVKTenantContext _tenantContext = tenantContext;
    private readonly VKMultiTenancyHttpOptions _options = options;
    private readonly ILogger<VKTenantHeaderDelegatingHandler> _logger = logger;

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        // 1. Get current tenant from context
        var currentTenantId = _tenantContext.TenantId;

        // 2. Inject header if tenant is resolved and not default
        if (currentTenantId != VKTenantId.Default && !request.Headers.Contains(_options.PropagationHeaderName))
        {
            var tenantIdStr = currentTenantId.ToString();
            _logger.LogTenantPropagation(tenantIdStr, request.RequestUri?.ToString());
            MultiTenancyHttpDiagnostics.RecordPropagation(tenantIdStr, request.RequestUri?.ToString());
            request.Headers.Add(_options.PropagationHeaderName, tenantIdStr);
        }
        else
        {
            _logger.LogPropagationSkipped(request.RequestUri?.ToString());
        }

        // 3. Proceed with the request
        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
