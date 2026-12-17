using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;


[VKOptions]
public sealed partial record VKAfferentGuardrailsOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = true;
    public bool EnableContentModeration { get; init; } = true;
    public bool EnableInjectionDetection { get; init; } = true;
    public bool EnablePrivacyFiltering { get; init; } = false;
    public bool BlockOnViolation { get; init; } = true;
}
