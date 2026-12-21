using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Runtime provider execution credentials and model configuration resolved dynamically
/// for a specific <see cref="VKAICapability"/> (for example from a tenant-scoped Synapse connection store).
/// </summary>
public sealed record VKAIExecutionSettings
{
    /// <summary>Target AI provider platform.</summary>
    public required VKAIProviderType Provider { get; init; }

    /// <summary>Decrypted API key for the provider, if required.</summary>
    public VKSensitiveString? ApiKey { get; init; }

    /// <summary>Optional custom endpoint URI; <see langword="null"/> uses the provider's official cloud endpoint.</summary>
    public string? Endpoint { get; init; }

    /// <summary>Effective model identifier for the resolved capability.</summary>
    public string? ModelId { get; init; }

    /// <summary>Optional default voice identifier (applicable to TTS).</summary>
    public string? Voice { get; init; }
}

/// <summary>
/// Optional runtime hook allowing AI execution engines (such as MEAI) to resolve per-tenant / per-capability
/// provider settings dynamically without requiring static provider settings in configuration.
/// </summary>
public interface IVKAIExecutionSettingsResolver
{
    /// <summary>
    /// Attempts to resolve dynamic execution settings for the given capability and optional request overrides.
    /// Return <see langword="null"/> to fall back to routing policy or static configuration.
    /// </summary>
    ValueTask<VKAIExecutionSettings?> ResolveAsync(
        VKAICapability capability,
        VKAIProviderType? requestedProvider = null,
        string? requestedModelId = null,
        CancellationToken cancellationToken = default);
}
