using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Domain contract for single-turn semantic intent triage, response gating, and query cue extraction.
/// Independent of <c>VKPsycheContext</c> so hosts can invoke it before prompt assembly (ADR-026).
/// Follows CS.01, CS.03, and AP.01.
/// </summary>
public interface IVKIntentRouter
{
    /// <summary>
    /// Routes the provided user input to a classified <see cref="VKIntentContext"/>.
    /// </summary>
    Task<VKResult<VKIntentContext>> RouteAsync(
        string input,
        VKIntentArgs? args = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Routes the provided user input to a host-defined strongly-typed intent classification DTO
    /// via <see cref="IVKStructuredOutputProcessor"/>.
    /// </summary>
    Task<VKResult<TIntent>> RouteAsync<TIntent>(
        string input,
        VKIntentArgs? args = null,
        CancellationToken cancellationToken = default) where TIntent : class, new();

    /// <summary>
    /// Evaluates a declarative <see cref="IVKIntentContract{TSelf}"/> contract using compile-time generated plans,
    /// per-field confidence gating, turn-budget sharing, and conditional generation ([ADR-027]).
    /// </summary>
    Task<VKResult<VKIntentResult<TIntent>>> EvaluateAsync<TIntent>(
        string input,
        VKIntentArgs? args = null,
        CancellationToken cancellationToken = default) where TIntent : class, IVKIntentContract<TIntent>;
}
