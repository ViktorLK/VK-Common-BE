using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Authorization;

/// <summary>
/// Defines the contract for accessing tenant-specific permissions.
/// </summary>
public interface IVKTenantPermissionStore
{
    /// <summary>
    /// Gets the list of permissions assigned to a specific tenant.
    /// </summary>
    /// <param name="tenantId">The unique identifier of the tenant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A list of permission keys.</returns>
    ValueTask<VKResult<IReadOnlyList<string>>> GetTenantPermissionsAsync(string tenantId, CancellationToken cancellationToken = default);
}
