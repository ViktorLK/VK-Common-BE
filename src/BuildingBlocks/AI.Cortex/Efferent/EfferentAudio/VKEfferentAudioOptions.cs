using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;


[VKOptions]
public sealed partial record VKEfferentAudioOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = false;
    public string DefaultVoice { get; init; } = "alloy";
    public float Speed { get; init; } = 1.0f;
}
