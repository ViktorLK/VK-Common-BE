using System.Collections.Generic;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse;

[VKOptions]
public sealed partial record VKSecurityOptions : IVKBlockOptions
{
    /// <summary>
    /// Gets the explicit allowlist of restricted or private HTTPS endpoint URIs permitted by host configuration.
    /// </summary>
    public IReadOnlyList<string> AllowedEndpoints { get; init; } = [];

    /// <summary>
    /// Gets the optional allowlist of authorized BYOK API keys.
    /// </summary>
    public IReadOnlyList<string> AllowedByokKeys { get; init; } = [];
}
