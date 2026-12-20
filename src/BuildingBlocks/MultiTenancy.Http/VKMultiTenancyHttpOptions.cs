using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Http;

/// <summary>
/// Configuration options for the MultiTenancy.Http module.
/// </summary>
[VKOptions]
public sealed partial record VKMultiTenancyHttpOptions : IVKBlockOptions
{
            /// <summary>
    /// Gets or sets the HTTP header name used for tenant propagation in outgoing requests.
    /// Default is <c>"X-Tenant-Id"</c>.
    /// </summary>
    public string PropagationHeaderName { get; init; } = "X-Tenant-Id";
}
