using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Options for Eidos Materialization Feature slice.
/// Governed by [BB.05] & [BB.07].
/// </summary>
[VKOptions]
public sealed partial record VKMaterializationOptions : IVKBlockOptions // [AP.01]
{
    public bool AutoExtractMarkdownJson { get; init; } = true;
    public VKMaterializationToleranceMode ToleranceMode { get; init; } = VKMaterializationToleranceMode.Strict;
}
