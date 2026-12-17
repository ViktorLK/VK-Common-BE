using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Domain contract for arbitrating conflicting intent classifications or disambiguating user goals.
/// Follows CS.01, CS.03, and AP.01.
/// </summary>
public interface IVKIntentArbiter
{
    /// <summary>
    /// Resolves ambiguous or conflicting intent candidates into a definitive intent context.
    /// </summary>
    Task<VKResult<VKIntentContext>> ArbitrateAsync(
        string input,
        VKIntentArbiterArgs args,
        CancellationToken cancellationToken = default);
}
