using System.Collections.Generic;
using VK.Blocks.AI.Psyche;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Explicit execution context passed to <see cref="IVKOutputEffectHandler"/> instances.
/// </summary>
public sealed record VKOutputEffectContext(
    VKSessionId SessionId,
    string CorrelationId,
    string? TurnId,
    IReadOnlyDictionary<string, object> Metadata);
