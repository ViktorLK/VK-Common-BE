using VK.Blocks.Core;

namespace VK.Blocks.BackgroundJobs;

[VKOptions]
public sealed partial record VKConcurrencyOptions : IVKBlockOptions
{
    public int MaxConcurrentJobsPerType { get; init; } = 10;
}
