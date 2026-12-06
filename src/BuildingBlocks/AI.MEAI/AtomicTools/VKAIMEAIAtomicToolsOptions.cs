using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI;

/// <summary>
/// Configuration options for the VK.Blocks.AI.MEAI AtomicTools slice.
/// </summary>
// [SG Marker]
[VKOptions]
public sealed partial record VKAIMEAIAtomicToolsOptions : IVKBlockOptions
{
    /// <summary>
    /// Gets or sets the maximum character length allowed for an atomic tool result before truncation.
    /// Defaults to 32768 characters; set to <see langword="null"/> to disable truncation.
    /// </summary>
    public int? MaxResultLength { get; init; } = 32_768;
}
