using System;
using System.Collections.Generic;

namespace VK.Blocks.AI;

/// <summary>
/// Lightweight, long-lived audit metadata record separating lineage, routing, usage, and Eidos parse diagnostics from raw payloads.
/// </summary>
public sealed record VKAIAuditRecord
{
    // 1. Correlation & Lineage
    public required Guid AuditId { get; init; }
    public Guid? ParentAuditId { get; init; }
    public required string TenantId { get; init; }
    public string? SubjectId { get; init; }
    public string? SessionId { get; init; }
    public string? TurnId { get; init; }
    public string? TraceId { get; init; }
    public string? SpanId { get; init; }
    public string? InvocationId { get; init; }
    public int AttemptNumber { get; init; } = 1;

    // 2. Origin & Kind
    public required VKAIAuditOrigin Origin { get; init; }
    public required VKAIAuditRecordKind RecordKind { get; init; }
    public required string OperationKind { get; init; }

    // 3. Call & Routing Facts
    public string? RoutingProfile { get; init; }
    public string? ConnectionId { get; init; }
    public string? Provider { get; init; }
    public string? RequestedModelId { get; init; }
    public string? ActualModelId { get; init; }
    public bool WasFailover { get; init; }
    public bool WasDowngraded { get; init; }
    public string? ParameterSummary { get; init; }
    public string? PromptHash { get; init; }
    public string? PromptVersion { get; init; }

    // 4. Usage & Latency
    public long? InputTokens { get; init; }
    public long? OutputTokens { get; init; }
    public long? CachedTokens { get; init; }
    public long? ReasoningTokens { get; init; }
    public double DurationMs { get; init; }
    public double? TimeToFirstTokenMs { get; init; }
    public string? FinishReason { get; init; }
    public decimal? EstimatedCost { get; init; }
    public string? CostLedgerRef { get; init; }

    // 5. Outcome & Eidos Diagnostics
    public required VKAIAuditOutcome Outcome { get; init; }
    public string? ErrorCode { get; init; }
    public string? ContractName { get; init; }
    public string? ContractVersion { get; init; }
    public string? SchemaFingerprint { get; init; }
    public string? ExpressionMode { get; init; }
    public VKStructuredParseStatus StructuredParseStatus { get; init; } = VKStructuredParseStatus.None;

    // 6. Context Lineage (IDs only, zero raw text)
    public string? PersonaId { get; init; }
    public string? PresetId { get; init; }
    public IReadOnlyList<string> DirectiveIds { get; init; } = [];
    public IReadOnlyList<string> PatternIds { get; init; } = [];
    public IReadOnlyList<string> KnowledgeIds { get; init; } = [];
    public IReadOnlyList<string> AppliedEffectHandlers { get; init; } = [];

    // 7. Compliance & Storage Reference
    public required VKAIAuditCaptureLevel CaptureLevel { get; init; }
    public bool HasPayload { get; init; }
    public Guid? PayloadRefId { get; init; }
    public string? PayloadHash { get; init; }
    public Guid? IntegrityBatchId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
}
