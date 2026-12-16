using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Domain protocol for stateless single-turn pragmatic subtext appraisal, Theory of Mind inference,
/// and conversational risk anticipation via the <see cref="IVKStructuredOutputProcessor"/> seam ([CTX-01], [CTX-08]).
/// Follows CS.01, CS.03, and AP.01.
/// </summary>
public interface IVKAppraisalEngine
{
    /// <summary>
    /// Evaluates pragmatic subtext, unstated intent, and conversational risks for the current turn.
    /// </summary>
    Task<VKResult<VKAppraisal>> AppraiseAsync(
        string input,
        VKIntentContext? intent = null,
        VKAppraisalArgs? args = null,
        CancellationToken cancellationToken = default);
}
