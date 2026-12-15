using System;
using System.ComponentModel.DataAnnotations;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.EFCore;

/// <summary>
/// Database entity representing an immutable AI invocation cost ledger entry.
/// Follows CS.05, CS.08.
/// </summary>
[VKPersistEntity(TableName = "VK_AI_Synapse_CostLedger")]
public sealed class VKAICostLedgerEntity : IVKTenantScoped
{
    [VKPersistKey(Order = 1)]
    [VKPersistIndex(Group = "TenantId_ScopeKey_RecordedAt", Order = 1)]
    public VKTenantId TenantId { get; set; }

    [VKPersistKey(Order = 2)]
    [Required]
    [MaxLength(128)]
    public required string InvocationId { get; set; }

    public int AttemptNo { get; set; } = 1;

    [Required]
    [MaxLength(128)]
    [VKPersistIndex(Group = "TenantId_ScopeKey_RecordedAt", Order = 2)]
    public required string ScopeKey { get; set; }

    [MaxLength(128)]
    public string? TraceId { get; set; }

    [MaxLength(128)]
    public string? SessionId { get; set; }

    [MaxLength(128)]
    public string? RunId { get; set; }

    [Required]
    [MaxLength(64)]
    public required string Provider { get; set; }

    [Required]
    [MaxLength(128)]
    public required string ModelId { get; set; }

    public bool IsPriced { get; set; }

    public decimal Amount { get; set; }

    public long PromptTokens { get; set; }

    public long CompletionTokens { get; set; }

    public long CachedTokens { get; set; }

    public long ReasoningTokens { get; set; }

    public long DurationMs { get; set; }

    public decimal EstimatedCost { get; set; }

    [VKPersistIndex(Group = "TenantId_ScopeKey_RecordedAt", Order = 3)]
    public DateTimeOffset RecordedAt { get; set; }
}
