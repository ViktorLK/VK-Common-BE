using System;
using System.ComponentModel.DataAnnotations;
using VK.Blocks.AI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.EFCore;

/// <summary>
/// Tenant-scoped entity mapping an AI capability slot (<see cref="VKAICapability"/>)
/// to a specific Synapse <see cref="VKAIConnectionEntity"/> and optional model/voice override.
/// </summary>
[VKPersistEntity(TableName = "VK_AI_Synapse_CapabilityBinding")]
public sealed class VKAICapabilityBindingEntity : IVKTenantScoped, IVKAuditable
{
    [VKPersistIndex(Group = "TenantId_Capability", Order = 1)]
    public VKTenantId TenantId { get; set; }

    [VKPersistKey]
    public Guid Id { get; set; }

    [VKPersistIndex(Group = "TenantId_Capability", Order = 2)]
    public VKAICapability Capability { get; set; }

    public Guid? ConnectionId { get; set; }

    [MaxLength(128)]
    public string? ModelId { get; set; }

    [MaxLength(64)]
    public string? Voice { get; set; }

    public bool IsEnabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
    public VKUserId? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public VKUserId? UpdatedBy { get; set; }
}
