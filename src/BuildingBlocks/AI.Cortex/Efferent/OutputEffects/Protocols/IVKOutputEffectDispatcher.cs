using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Dispatches materialized structured output models to registered <see cref="IVKOutputEffectHandler"/> instances.
/// </summary>
public interface IVKOutputEffectDispatcher
{
    /// <summary>
    /// Dispatches the materialized structured model to all matching handlers.
    /// </summary>
    Task<VKResult> DispatchAsync(
        object structuredModel,
        VKOutputEffectContext effectContext,
        CancellationToken cancellationToken = default);
}
