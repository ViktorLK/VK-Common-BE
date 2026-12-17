using System;

namespace VK.Blocks.AI;

/// <summary>
/// Isolated audit payload container for short-lived, redactable, and independently erasable request/response bodies.
/// </summary>
public sealed record VKAIAuditPayload
{
    public required Guid PayloadRefId { get; init; }
    public required Guid AuditId { get; init; }
    public required string TenantId { get; init; }
    public VKAIAuditPayloadStorageMode StorageMode { get; init; } = VKAIAuditPayloadStorageMode.Inline;
    public string? RequestPayload { get; init; }
    public string? ResponsePayload { get; init; }
    public string? ToolPayload { get; init; }
    public string? GuardrailDetail { get; init; }
    public string? BlobReference { get; init; }
    public string? EncryptionKeyId { get; init; }
    public bool IsTruncated { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
}
