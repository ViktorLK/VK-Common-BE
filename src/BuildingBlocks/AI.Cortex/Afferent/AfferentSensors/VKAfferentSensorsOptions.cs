using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;


[VKOptions]
public sealed partial record VKAfferentSensorsOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = true;
    public int MaxEventQueueSize { get; init; } = 100;
}
