using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Non-blocking audit emission port implemented by NoOp in <c>VK.Blocks.AI</c> and overridden by <c>AI.Vestige</c>.
/// </summary>
public interface IVKAIAuditSink
{
    /// <summary>
    /// Enqueues an audit metadata record and optional payload for asynchronous persistence.
    /// </summary>
    ValueTask<VKResult> EnqueueAsync(
        VKAIAuditRecord record,
        VKAIAuditPayload? payload = null,
        CancellationToken cancellationToken = default);
}
