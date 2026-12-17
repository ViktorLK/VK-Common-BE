using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;


[VKOptions]
public sealed partial record VKAfferentAudioOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = true;
    public string DefaultLanguage { get; init; } = "ja";
    public bool EnableTimestamps { get; init; } = true;
    public bool EnableDiarization { get; init; } = false;
    public int MaxAudioDurationSeconds { get; init; } = 600;
}
