using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.EFCore;

/// <summary>
/// EF Core entity for long-lived AI audit metadata records (<c>VK_AI_Vestige_Records</c>).
/// Configuration, model contributor, and mapper are source-generated via <see cref="VKPersistEntityAttribute"/> ([CS.08]).
/// </summary>
[VKPersistEntity(typeof(VKAIAuditRecord), TableName = "VK_AI_Vestige_Records", GenerateAggregateRepository = false, GenerateQueriesAndSpecs = false)]
public sealed class VKAIAuditRecordEntity
{
    [VKPersistKey]
    [VKPersistColumn(Name = "Id")]
    [VKPersistIndex(Group = "TenantId_CreatedAt_Id", Order = 3, GenerateQuery = false)]
    [VKPersistIndex(Group = "TenantId_SessionId_CreatedAt_Id", Order = 4, GenerateQuery = false)]
    public Guid AuditId { get; set; }

    public Guid? ParentAuditId { get; set; }

    [Required]
    [MaxLength(128)]
    [VKPersistIndex(Group = "TenantId_CreatedAt_Id", Order = 1, GenerateQuery = false)]
    [VKPersistIndex(Group = "TenantId_SessionId_CreatedAt_Id", Order = 1, GenerateQuery = false)]
    [VKPersistIndex(Group = "TenantId_TraceId", Order = 1, GenerateQuery = false)]
    public required string TenantId { get; set; }

    [MaxLength(128)]
    public string? SubjectId { get; set; }

    [MaxLength(128)]
    [VKPersistIndex(Group = "TenantId_SessionId_CreatedAt_Id", Order = 2, GenerateQuery = false)]
    public string? SessionId { get; set; }

    [MaxLength(128)]
    public string? TurnId { get; set; }

    [MaxLength(128)]
    [VKPersistIndex(Group = "TenantId_TraceId", Order = 2, GenerateQuery = false)]
    public string? TraceId { get; set; }

    [MaxLength(64)]
    public string? SpanId { get; set; }

    [MaxLength(128)]
    public string? InvocationId { get; set; }

    public int AttemptNumber { get; set; } = 1;

    public VKAIAuditOrigin Origin { get; set; }
    public VKAIAuditRecordKind RecordKind { get; set; }

    [Required]
    [MaxLength(128)]
    public required string OperationKind { get; set; }

    [MaxLength(128)]
    public string? RoutingProfile { get; set; }

    [MaxLength(128)]
    public string? ConnectionId { get; set; }

    [MaxLength(64)]
    public string? Provider { get; set; }

    [MaxLength(128)]
    public string? RequestedModelId { get; set; }

    [MaxLength(128)]
    public string? ActualModelId { get; set; }

    public bool WasFailover { get; set; }
    public bool WasDowngraded { get; set; }

    [MaxLength(1024)]
    public string? ParameterSummary { get; set; }

    [MaxLength(128)]
    public string? PromptHash { get; set; }

    [MaxLength(64)]
    public string? PromptVersion { get; set; }

    public long? InputTokens { get; set; }
    public long? OutputTokens { get; set; }
    public long? CachedTokens { get; set; }
    public long? ReasoningTokens { get; set; }
    public double DurationMs { get; set; }
    public double? TimeToFirstTokenMs { get; set; }

    [MaxLength(64)]
    public string? FinishReason { get; set; }

    [VKPersistColumn(Precision = 18, Scale = 8)]
    public decimal? EstimatedCost { get; set; }

    [MaxLength(128)]
    public string? CostLedgerRef { get; set; }

    public VKAIAuditOutcome Outcome { get; set; }

    [MaxLength(128)]
    public string? ErrorCode { get; set; }

    [MaxLength(256)]
    public string? ContractName { get; set; }

    [MaxLength(64)]
    public string? ContractVersion { get; set; }

    [MaxLength(128)]
    public string? SchemaFingerprint { get; set; }

    [MaxLength(64)]
    public string? ExpressionMode { get; set; }

    public VKStructuredParseStatus StructuredParseStatus { get; set; }

    [MaxLength(128)]
    public string? PersonaId { get; set; }

    [MaxLength(128)]
    public string? PresetId { get; set; }

    [VKPersistJson(MaxLength = 4000)]
    public IReadOnlyList<string> DirectiveIds { get; set; } = [];

    [VKPersistJson(MaxLength = 4000)]
    public IReadOnlyList<string> PatternIds { get; set; } = [];

    [VKPersistJson(MaxLength = 4000)]
    public IReadOnlyList<string> KnowledgeIds { get; set; } = [];

    [VKPersistJson(MaxLength = 4000)]
    public IReadOnlyList<string> AppliedEffectHandlers { get; set; } = [];

    public VKAIAuditCaptureLevel CaptureLevel { get; set; }
    public bool HasPayload { get; set; }
    public Guid? PayloadRefId { get; set; }

    [MaxLength(128)]
    public string? PayloadHash { get; set; }

    public Guid? IntegrityBatchId { get; set; }

    [VKPersistIndex(Group = "TenantId_CreatedAt_Id", Order = 2, GenerateQuery = false)]
    [VKPersistIndex(Group = "TenantId_SessionId_CreatedAt_Id", Order = 3, GenerateQuery = false)]
    public DateTimeOffset CreatedAt { get; set; }

    [VKPersistIndex(GenerateQuery = false)]
    public DateTimeOffset? ExpiresAt { get; set; }
}
