using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// <see cref="IVKStructuredOutputProcessor"/> adapter backed by <see cref="IVKOutputContractOrchestrator"/>.
/// Bridges the vendor- and Psyche-neutral <c>VK.Blocks.AI</c> seam to <c>AI.Eidos</c> ([ARCH-02], [EID-01]).
/// </summary>
internal sealed class EidosStructuredOutputProcessor(
    IVKOutputContractOrchestrator orchestrator) : IVKStructuredOutputProcessor
{
    private readonly IVKOutputContractOrchestrator _orchestrator = VKGuard.NotNull(orchestrator);

    public bool IsConfigured => true;

    public async Task<VKResult<VKStructuredOutputPreparation>> PrepareAsync(
        VKStructuredOutputRequest request,
        VKChatArgs? chatArgs = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        IVKContractSpec spec;
        if (!string.IsNullOrWhiteSpace(request.ContractName))
        {
            spec = VKContractSpecFactory.Named(request.ContractName, request.ContractVersion);
        }
        else if (request.TargetType is not null)
        {
            spec = VKContractSpecFactory.ForType(request.TargetType, contractName: null, version: request.ContractVersion);
        }
        else
        {
            return VKResult.Failure<VKStructuredOutputPreparation>(
                VKAIErrors.InvalidRequest("Structured output request must specify either TargetType or ContractName."));
        }

        VKAIEidosExpressionMode? preferredMode = null;
        if (request.PreferredMode.HasValue)
        {
            switch (request.PreferredMode.Value)
            {
                case VKStructuredOutputMode.StructuredOutput:
                    preferredMode = VKAIEidosExpressionMode.StructuredOutput;
                    break;
                case VKStructuredOutputMode.PromptJson:
                    preferredMode = VKAIEidosExpressionMode.PromptJson;
                    break;
                default:
                    return VKResult.Failure<VKStructuredOutputPreparation>(
                        VKAIErrors.InvalidRequest($"Structured output mode '{request.PreferredMode.Value}' is not supported."));
            }
        }

        var prepResult = await _orchestrator.PrepareAsync(
            new VKAIEidosRequestArgs
            {
                ContractSpec = spec,
                PreferredMode = preferredMode
            },
            chatArgs,
            cancellationToken).ConfigureAwait(false);

        if (prepResult.IsFailure)
        {
            return VKResult.Failure<VKStructuredOutputPreparation>(prepResult.Errors);
        }

        var prep = prepResult.Value;
        return VKResult.Success(new VKStructuredOutputPreparation
        {
            ProjectedChatArgs = prep.ProjectedChatArgs,
            HeaderPromptInstruction = prep.HeaderInstruction,
            TailPromptInstruction = prep.TailInstruction,
            TargetType = request.TargetType,
            ProviderState = prep,
            NaturalLanguageExtractor = request.NaturalLanguageExtractor
        });
    }

    public VKResult<VKStructuredOutputResult> Complete(
        string rawResponse,
        VKStructuredOutputPreparation preparation)
    {
        VKGuard.NotNull(preparation);

        if (preparation.ProviderState is not VKAIEidosPreparationResult eidosPrep)
        {
            return VKResult.Failure<VKStructuredOutputResult>(
                VKAIErrors.InvalidRequest("Structured output preparation state is missing or incompatible with AI.Eidos."));
        }

        var targetType = preparation.TargetType ?? typeof(Dictionary<string, object?>);
        var matResult = _orchestrator.Materialize(
            rawResponse,
            targetType,
            eidosPrep.Contract,
            eidosPrep.Negotiation);

        if (matResult.IsFailure)
        {
            return VKResult.Failure<VKStructuredOutputResult>(matResult.Errors);
        }

        var envelope = matResult.Value;
        string? naturalLanguage = envelope.Model is IVKNaturalLanguageContent nlc
            ? nlc.ToNaturalLanguage()
            : envelope.Model is not null
                ? preparation.NaturalLanguageExtractor?.Invoke(envelope.Model)
                : null;

        return VKResult.Success(new VKStructuredOutputResult
        {
            Envelope = envelope,
            RawJson = envelope.RawContent,
            NaturalLanguageContent = naturalLanguage
        });
    }
}
