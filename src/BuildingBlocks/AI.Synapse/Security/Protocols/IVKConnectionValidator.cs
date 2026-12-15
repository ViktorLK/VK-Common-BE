using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse;

/// <summary>
/// Security guard service responsible for validating connection overrides (SSRF protection & BYOK ownership).
/// </summary>
public interface IVKConnectionValidator
{
    /// <summary>
    /// Validates whether the given endpoint URI is in the permitted allowlist.
    /// Prevents SSRF attacks from arbitrary request-level endpoint overrides.
    /// </summary>
    VKResult ValidateEndpoint(string? endpoint);

    /// <summary>
    /// Validates whether the given API Key matches an authorized BYOK credential.
    /// </summary>
    VKResult ValidateApiKey(VKSensitiveString? apiKey);

    /// <summary>
    /// Validates that a connection's origin, credential reference scheme, and quota policy binding
    /// satisfy the trust boundary between tenant BYOK and platform-managed connections.
    /// </summary>
    VKResult ValidateConnectionOriginAndCredential(VKAIConnection connection);

    /// <summary>
    /// Performs full invariant validation for an AI connection (endpoint, origin, credential scheme, and quota policy binding).
    /// Intended for reuse by both write-side management services and read-side routing policies.
    /// </summary>
    VKResult ValidateConnection(VKAIConnection connection);
}
