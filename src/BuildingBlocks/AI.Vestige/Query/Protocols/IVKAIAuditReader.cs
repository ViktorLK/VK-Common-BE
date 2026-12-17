using System;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Read-only keyset-paginated audit query port consumed by <c>AI.Probe</c> and diagnostic UIs.
/// </summary>
public interface IVKAIAuditReader
{
    Task<VKResult<VKAIAuditPage>> QueryAsync(
        VKAIAuditQuery query,
        CancellationToken cancellationToken = default);

    Task<VKResult<VKAIAuditPayload?>> GetPayloadAsync(
        string tenantId,
        Guid auditId,
        CancellationToken cancellationToken = default);
}
