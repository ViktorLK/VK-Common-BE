using System.Collections.Generic;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Options controlling capture level resolution, error-triggered upgrades, and payload size bounds.
/// </summary>
[VKOptions]
public sealed partial record VKAILevelsOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = true;
    public VKAIAuditCaptureLevel DefaultLevel { get; init; } = VKAIAuditCaptureLevel.Metadata;
    public bool UpgradeOnError { get; init; } = true;
    public VKAIAuditCaptureLevel ErrorUpgradeLevel { get; init; } = VKAIAuditCaptureLevel.Redacted;
    public int MaxPayloadBytes { get; init; } = 65_536;
    public bool IgnoreEvaluationOrigin { get; init; } = true;
    public IReadOnlyDictionary<string, VKAIAuditCaptureLevel> TenantOverrides { get; init; } = new Dictionary<string, VKAIAuditCaptureLevel>();
}
