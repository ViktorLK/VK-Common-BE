using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Audit.Internal;

/// <summary>
/// Fallback <see cref="IVKAIAuditSink"/> used when no concrete audit provider (such as <c>AI.Vestige</c>) is registered.
/// </summary>
internal sealed class NoOpAIAuditSink : IVKAIAuditSink
{
    public ValueTask<VKResult> EnqueueAsync(
        VKAIAuditRecord record,
        VKAIAuditPayload? payload = null,
        CancellationToken cancellationToken = default)
    {
        _ = record;
        _ = payload;
        _ = cancellationToken;
        return ValueTask.FromResult(VKResult.Success());
    }
}
