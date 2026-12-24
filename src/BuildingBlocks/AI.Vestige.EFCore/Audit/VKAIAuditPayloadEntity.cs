using System;
using System.ComponentModel.DataAnnotations;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.EFCore;

/// <summary>
/// EF Core entity for isolated, short-lived, and independently erasable AI audit payloads (<c>VK_AI_Vestige_Payloads</c>).
/// Configuration, model contributor, and mapper are source-generated via <see cref="VKPersistEntityAttribute"/> ([CS.08]).
/// </summary>
[VKPersistEntity(typeof(VKAIAuditPayload), TableName = "VK_AI_Vestige_Payloads", GenerateAggregateRepository = false, GenerateQueriesAndSpecs = false)]
public sealed class VKAIAuditPayloadEntity
{
    [VKPersistKey]
    [VKPersistColumn(Name = "Id")]
    public Guid PayloadRefId { get; set; }

    [VKPersistIndex(Group = "TenantId_AuditId", Order = 2, GenerateQuery = false)]
    public Guid AuditId { get; set; }

    [Required]
    [MaxLength(128)]
    [VKPersistIndex(Group = "TenantId_AuditId", Order = 1, GenerateQuery = false)]
    public required string TenantId { get; set; }

    public VKAIAuditPayloadStorageMode StorageMode { get; set; }

    [MaxLength(65_536)]
    public string? RequestPayload { get; set; }

    [MaxLength(65_536)]
    public string? ResponsePayload { get; set; }

    [MaxLength(65_536)]
    public string? ToolPayload { get; set; }

    [MaxLength(65_536)]
    public string? GuardrailDetail { get; set; }

    [MaxLength(1024)]
    public string? BlobReference { get; set; }

    [MaxLength(256)]
    public string? EncryptionKeyId { get; set; }

    public bool IsTruncated { get; set; }

    [VKPersistIndex(GenerateQuery = false)]
    public DateTimeOffset? ExpiresAt { get; set; }
}
