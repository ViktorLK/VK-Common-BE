using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Options controlling typed structured output effect dispatching in <c>AI.Efferent</c>.
/// </summary>
[VKOptions]
public sealed partial record VKOutputEffectsOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = true;
    public bool SkipOnWeaveOrSandbox { get; init; } = true;
    public bool StopOnFirstError { get; init; } = true;
}
