using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Options controlling the bounded async capture queue, batch flush cadence, and fail-open/fail-closed behavior.
/// </summary>
[VKOptions]
public sealed partial record VKAICaptureOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = true;
    public int QueueCapacity { get; init; } = 4096;
    public int BatchSize { get; init; } = 64;
    public int FlushIntervalMs { get; init; } = 1000;
    public bool DropOldestOnFull { get; init; }
    public bool FailClosedOnError { get; init; }
    public int InMemoryMaxRecords { get; init; } = 2048;
    public double DegradedQueueUtilizationThreshold { get; init; } = 0.8;
    public int DegradedConsecutiveFailuresThreshold { get; init; } = 3;
}
