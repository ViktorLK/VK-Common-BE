using System.Diagnostics.CodeAnalysis;

namespace VK.Blocks.AI.Psyche;

/// <summary>
/// Defines the order sequence for standard weaving tasks.
/// Tasks are executed in ascending order.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Static constants class without logic.")]
public static class VKWeavingTaskOrder
{
    /// <summary>
    /// Defines the order for variable and placeholder replacement steps (injecting dynamic values into templates).
    /// Runs before truncation so token budget evaluation reflects actual rendered content.
    /// </summary>
    public const int Replacement = 300;

    /// <summary>
    /// Defines the order for truncation and pruning steps (e.g., token limit enforcement, trimming old history).
    /// </summary>
    public const int Truncate = 400;

    /// <summary>
    /// Defines the order for derived timeline temporal marker injection.
    /// Runs after <see cref="Truncate"/> so markers are computed strictly from surviving history messages
    /// without orphaned markers for pruned turns, and before <see cref="CacheAdvisor"/> and <see cref="Weaving"/>.
    /// </summary>
    public const int TemporalMarkers = 500;

    /// <summary>
    /// Defines the order for the non-intrusive Prompt Cache Advisor (PCA) linting step.
    /// Runs after truncation and immediately before final tapestry assembly so only surviving segments are analyzed.
    /// </summary>
    public const int CacheAdvisor = 950;

    /// <summary>
    /// Defines the final weaving assembly step where fragments are stitched together into the tapestry.
    /// </summary>
    public const int Weaving = 1000;

    /// <summary>
    /// A reserved order indicating the absolute final step in the pipeline.
    /// </summary>
    public const int Last = int.MaxValue;
}
