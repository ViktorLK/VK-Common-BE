using System.Diagnostics.CodeAnalysis;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.OpenAI;

/// <summary>
/// Architectural marker for the VK.Blocks.AI.MEAI.OpenAI vendor adapter sub-package.
/// Adheres to ARCH-04, BB.02, and AP.02.
/// </summary>
// [SG Marker]
[ExcludeFromCodeCoverage(Justification = "Marker type used for dependency resolution and metadata; contains no business logic.")]
[VKBlockMarker(Dependencies = [typeof(VKAIMEAIBlock)], Toggleable = false)]
public sealed partial class VKAIMEAIOpenAIBlock
{
}
