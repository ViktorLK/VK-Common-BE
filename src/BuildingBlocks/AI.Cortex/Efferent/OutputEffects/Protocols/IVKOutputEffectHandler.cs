using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Handles typed domain side effects declared by a materialized structured output model from <c>AI.Eidos</c>.
/// </summary>
public interface IVKOutputEffectHandler
{
    /// <summary>
    /// Determines whether this handler applies to the materialized structured model.
    /// </summary>
    bool CanHandle(object structuredModel);

    /// <summary>
    /// Applies domain side effects for the materialized structured model.
    /// </summary>
    Task<VKResult> HandleAsync(
        object structuredModel,
        VKOutputEffectContext effectContext,
        CancellationToken cancellationToken = default);
}
