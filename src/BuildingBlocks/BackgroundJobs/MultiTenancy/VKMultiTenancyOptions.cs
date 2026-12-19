using VK.Blocks.Core;

namespace VK.Blocks.BackgroundJobs;

[VKOptions]
public sealed partial record VKMultiTenancyOptions : IVKBlockOptions
{
    public bool RestoreTenantContext { get; init; } = true;
}
