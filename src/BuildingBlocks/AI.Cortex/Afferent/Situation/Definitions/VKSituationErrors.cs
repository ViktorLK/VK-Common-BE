using System.Diagnostics.CodeAnalysis;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Domain error constants for the Situational Presence feature slice.
/// Follows CS.01 and AP.03, mirroring VKProfileErrors.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Static error definitions and constant descriptors.")]
public static class VKSituationErrors
{
    public static readonly VKError NotFound = new("AI.Afferent.Situation.NotFound", "Situational presence was not found for the specified session.");
    public static readonly VKError AlreadyExists = new("AI.Afferent.Situation.AlreadyExists", "Situational presence already exists for the specified identifier.");
    public static readonly VKError InvalidId = new("AI.Afferent.Situation.InvalidId", "The provided situation identifier is invalid.");
}
