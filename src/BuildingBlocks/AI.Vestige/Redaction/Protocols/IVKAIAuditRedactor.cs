using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Synchronous, bounded-time one-way redactor executed on the hot path prior to queue insertion.
/// </summary>
public interface IVKAIAuditRedactor
{
    VKResult<VKAIAuditPayload> Redact(VKAIAuditPayload payload);
}
