using VK.Blocks.Core;

namespace VK.Blocks.BackgroundJobs;

[VKOptions]
public sealed partial record VKTestingOptions : IVKBlockOptions
{
    public bool ExecuteSynchronously { get; init; } = true;
}
