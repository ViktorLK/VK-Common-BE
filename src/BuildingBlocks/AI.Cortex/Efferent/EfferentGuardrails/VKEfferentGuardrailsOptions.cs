using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;


[VKOptions]
public sealed partial record VKEfferentGuardrailsOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = true;
    public bool EnableContentModeration { get; init; } = true;
    public bool EnableDataLeakPrevention { get; init; } = true;
    public bool BlockOnViolation { get; init; } = true;
}
