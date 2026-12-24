using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.AI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse;

/// <summary>
/// Manages per-modality AI capability bindings and evaluates runtime feature availability
/// for the active tenant without silently falling back to unsupported providers.
/// </summary>
public interface IVKAICapabilityService
{
    /// <summary>Evaluates runtime availability across all AI capability slots for the current tenant.</summary>
    Task<VKResult<VKAICapabilitiesSnapshot>> GetCapabilitiesAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates or updates the explicit connection and model binding for a capability slot.</summary>
    Task<VKResult<VKAICapabilityStatus>> UpsertBindingAsync(
        VKAICapability capability,
        VKUpsertAICapabilityBindingRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Clears any explicit capability binding for the given slot.</summary>
    Task<VKResult> ClearBindingAsync(VKAICapability capability, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves and validates the active binding for <paramref name="capability"/>,
    /// returning a validation failure if no usable provider is configured.
    /// </summary>
    Task<VKResult<VKResolvedAICapabilityBinding>> ResolveRequiredAsync(
        VKAICapability capability,
        VKAIProviderType? explicitProvider = null,
        string? explicitModelId = null,
        CancellationToken cancellationToken = default);
}
