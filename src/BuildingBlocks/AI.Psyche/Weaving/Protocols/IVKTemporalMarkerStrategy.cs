using System;

namespace VK.Blocks.AI.Psyche;

/// <summary>
/// Strategy protocol for deriving sparse temporal marker dividers from immutable message timestamps during prompt weaving.
/// Replace the default registration in DI to customize threshold logic, formatting, or persona/immersion-layer presentation
/// without mutating persisted <see cref="VKEchoTrace"/> history.
/// </summary>
public interface IVKTemporalMarkerStrategy
{
    /// <summary>
    /// Evaluates whether a temporal marker should be inserted immediately before the message at <paramref name="currentTimestamp"/>.
    /// </summary>
    /// <param name="previousTimestamp">
    /// The timestamp of the immediately preceding message in the retained timeline, or <see langword="null"/> for the first timestamped message.
    /// </param>
    /// <param name="currentTimestamp">The immutable timestamp of the current message being evaluated.</param>
    /// <param name="effectiveOptions">The merged weaving options (global defaults overridden by per-request <see cref="VKWeavingArgs"/>).</param>
    /// <param name="context">The active <see cref="VKPsycheContext"/> for persona/session-aware formatting strategies.</param>
    /// <returns>
    /// The rendered marker text to inject as a timeline segment, or <see langword="null"/> / whitespace to omit a marker before this message.
    /// </returns>
    string? FormatMarker(
        DateTimeOffset? previousTimestamp,
        DateTimeOffset currentTimestamp,
        VKWeavingOptions effectiveOptions,
        VKPsycheContext context);
}
