using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;


[VKOptions]
public sealed partial record VKAfferentTokenicsOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = true;
    public int MaxInputCharacters { get; init; } = 128_000;
    public int MaxInputTokens { get; init; } = 32768;
    public float BudgetWarningThreshold { get; init; } = 0.8f;
    public bool EnforceHardLimit { get; init; } = true;
}
