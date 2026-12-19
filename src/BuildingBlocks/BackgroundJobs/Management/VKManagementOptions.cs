using VK.Blocks.Core;

namespace VK.Blocks.BackgroundJobs;

[VKOptions]
public sealed partial record VKManagementOptions : IVKBlockOptions
{
    public bool EnableManualReplay { get; init; } = true;
}
