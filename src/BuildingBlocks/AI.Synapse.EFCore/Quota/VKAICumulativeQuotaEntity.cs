using System;
using System.ComponentModel.DataAnnotations;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.EFCore;

/// <summary>
/// Database entity tracking cumulative AI token and cost usage per scope.
/// Follows CS.05, CS.08.
/// </summary>
[VKPersistEntity(TableName = "VK_AI_Synapse_CumulativeQuota")]
public sealed class VKAICumulativeQuotaEntity : IVKTenantScoped
{
    [VKPersistKey(Order = 1)]
    public VKTenantId TenantId { get; set; }

    [VKPersistKey(Order = 2)]
    [Required]
    [MaxLength(128)]
    public required string ScopeKey { get; set; }

    public long TotalTokens { get; set; }

    public decimal TotalCost { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
