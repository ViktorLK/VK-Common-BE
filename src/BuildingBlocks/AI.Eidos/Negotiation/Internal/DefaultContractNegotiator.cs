using System;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Negotiation.Internal;

/// <summary>
/// Negotiates expression mode via explicit opt-in without automatic degradation to <c>PromptJson</c> ([AP.06], [EID-03]).
/// </summary>
internal sealed class DefaultContractNegotiator(
    VKNegotiationOptions options) : IVKContractNegotiator
{
    private readonly VKNegotiationOptions _options = VKGuard.NotNull(options);

    public VKResult<VKNegotiationResult> Negotiate(
        VKAIEidosResponseContract contract,
        VKNegotiationCapabilities capabilities,
        VKAIEidosExpressionMode? preferredMode = null)
    {
        VKGuard.NotNull(contract);
        VKGuard.NotNull(capabilities);

        var selectedMode = preferredMode ?? _options.DefaultPreferredMode;
        if (!Enum.IsDefined(selectedMode))
        {
            return VKResult.Failure<VKNegotiationResult>(
                VKAIEidosErrors.Negotiation.ModeNotSupported(selectedMode));
        }

        if (selectedMode == VKAIEidosExpressionMode.StructuredOutput &&
            capabilities.StructuredOutputCapability == VKModelCapabilityState.Unsupported)
        {
            var providerName = capabilities.Provider?.ToString() ?? "Unknown";
            var modelName = string.IsNullOrWhiteSpace(capabilities.ModelId) ? "Unknown" : capabilities.ModelId;
            return VKResult.Failure<VKNegotiationResult>(
                VKAIEidosErrors.Negotiation.StructuredOutputUnsupported(providerName, modelName));
        }

        return VKResult.Success(new VKNegotiationResult
        {
            SelectedMode = selectedMode,
            Contract = contract
        });
    }
}
