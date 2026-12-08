using System.Collections.Generic;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Options for Eidos Negotiation Feature slice.
/// </summary>
[VKOptions]
public sealed partial record VKNegotiationOptions : IVKBlockOptions
{
    /// <summary>
    /// Gets the default preferred expression mode when no per-request mode is specified.
    /// Defaults to <see cref="VKAIEidosExpressionMode.StructuredOutput"/>.
    /// </summary>
    public VKAIEidosExpressionMode DefaultPreferredMode { get; init; } = VKAIEidosExpressionMode.StructuredOutput;

    /// <summary>
    /// Custom capability overrides mapped by "provider:model" or "provider" keys.
    /// </summary>
    public IReadOnlyDictionary<string, VKNegotiationCapabilities> ProviderCapabilitiesOverrides { get; init; } = new Dictionary<string, VKNegotiationCapabilities>();

    /// <summary>
    /// Maximum number of entries retained in bounded negotiation projection caches.
    /// </summary>
    public int MaxCacheEntries { get; init; } = 1024;
}
