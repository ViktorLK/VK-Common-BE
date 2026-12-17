using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Options controlling split-TTL retention for metadata records and payloads, plus background cleanup cadence.
/// </summary>
[VKOptions]
public sealed partial record VKAIRetentionOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = true;
    public int MetadataTtlDays { get; init; } = 90;
    public int PayloadTtlDays { get; init; } = 14;
    public int CleanupIntervalMinutes { get; init; } = 60;
    public int CleanupBatchSize { get; init; } = 500;
    public int MaxBatchesPerRun { get; init; } = 20;
}
