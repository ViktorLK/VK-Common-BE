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
    /// Gets a value indicating whether local loopback endpoints (<c>http://localhost</c>, <c>http://127.0.0.1</c>,
    /// <c>http://[::1]</c>) are permitted for local self-hosted providers such as Ollama and GPT-SoVITS.
    /// Defaults to <see langword="false"/>.
    /// </summary>
    public bool AllowLocalLoopbackEndpoints { get; init; } = false;

    /// <summary>
    /// Gets the optional allowlist of authorized BYOK API keys.
    /// </summary>
    public IReadOnlyList<string> AllowedByokKeys { get; init; } = [];

    /// <summary>
    /// Gets the reserved credential reference prefix for platform-managed connections.
    /// </summary>
    public string PlatformCredentialPrefix { get; init; } = "platform:";

    /// <summary>
    /// Gets the explicit allowlist of permitted platform credential references (e.g., "platform:free-tier").
    /// </summary>
    public IReadOnlyList<string> AllowedPlatformCredentialRefs { get; init; } = [];
}
