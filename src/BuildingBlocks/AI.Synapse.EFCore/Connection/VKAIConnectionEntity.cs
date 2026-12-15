using System;
using System.ComponentModel.DataAnnotations;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.EFCore;

/// <summary>
/// Database entity representing a tenant-scoped AI connection channel in AI.Synapse.
/// Follows CS.05, CS.08.
/// </summary>
[VKPersistEntity(TableName = "VK_AI_Synapse_Connection")]
public sealed class VKAIConnectionEntity : IVKTenantScoped, IVKAuditable
{
    [VKPersistIndex(Group = "TenantId_IsDefault", Order = 1)]
    public VKTenantId TenantId { get; set; }

    [VKPersistKey]
    public required Guid Id { get; set; }

    [Required]
    [MaxLength(128)]
    public required string Name { get; set; }

    [VKPersistIndex(Group = "TenantId_IsDefault", Order = 2)]
    public bool IsDefault { get; set; }

    public VKAIConnectionOrigin Origin { get; set; } = VKAIConnectionOrigin.Tenant;

    [MaxLength(64)]
    public string? Provider { get; set; }

    [MaxLength(128)]
    public string? ModelId { get; set; }

    [MaxLength(128)]
    public string? DeploymentName { get; set; }

    [MaxLength(1024)]
    public string? ApiKey { get; set; }

    [MaxLength(512)]
    public string? Endpoint { get; set; }

    [MaxLength(64)]
    public string? Region { get; set; }

    [MaxLength(128)]
    public string? QuotaPolicyName { get; set; }

    public bool Enabled { get; set; } = true;

    public int MaxConcurrency { get; set; } = 10;

    public int? RpmLimit { get; set; }

    public int? TpmLimit { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public VKUserId? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public VKUserId? UpdatedBy { get; set; }
}
