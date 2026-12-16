using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Optional host extension point invoked after <typeparamref name="TIntent"/> evaluation inside the Psyche pipeline
/// to map domain pass-through fields onto <see cref="VKPsycheContext"/> (<c>OWN-CONTEXT-RESOLUTION</c>).
/// Follows CS.01, CS.03, and ARCH-09.
/// </summary>
/// <typeparam name="TIntent">The declarative intent contract type.</typeparam>
public interface IVKIntentTurnApplier<TIntent> where TIntent : class
{
    /// <summary>
    /// Applies host-specific semantics from <paramref name="intentResult"/> onto <paramref name="context"/>.
    /// </summary>
    Task<VKResult> ApplyAsync(
        VKPsycheContext context,
        VKIntentResult<TIntent> intentResult,
        CancellationToken cancellationToken = default);
}
