using System;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Keyset-paginated filter query for reading AI audit records.
/// </summary>
public sealed record VKAIAuditQuery
{
    public required string TenantId { get; init; }
    public string? SubjectId { get; init; }
    public string? SessionId { get; init; }
    public string? TurnId { get; init; }
    public string? TraceId { get; init; }
    public VKAIAuditOrigin? Origin { get; init; }
    public VKAIAuditRecordKind? RecordKind { get; init; }
    public VKAIAuditOutcome? Outcome { get; init; }
    public DateTimeOffset? FromUtc { get; init; }
    public DateTimeOffset? ToUtc { get; init; }
    public string? Cursor { get; init; }
    public int PageSize { get; init; } = 50;
}
