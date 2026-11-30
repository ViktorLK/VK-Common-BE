using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VK.Blocks.AI.Eidos.Common.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Default standalone cross-slice coordinator for contract preparation and purely local deterministic materialization.
/// </summary>
internal sealed class DefaultOutputContractOrchestrator(
    IVKSchemaResolver schemaResolver,
    IVKProviderCapabilityDetector capabilityDetector,
    IVKContractNegotiator negotiator,
    IVKContractProjector projector,
    IVKMaterializationValidator validator,
    IVKMaterializationBinder binder,
    IVKMaterializationRetryPolicy retryPolicy,
    TimeProvider timeProvider,
    IOptions<VKMaterializationOptions> materializationOptions,
    ILogger<DefaultOutputContractOrchestrator> logger) : IVKOutputContractOrchestrator
{
    private readonly IVKSchemaResolver _schemaResolver = VKGuard.NotNull(schemaResolver);
    private readonly IVKProviderCapabilityDetector _capabilityDetector = VKGuard.NotNull(capabilityDetector);
    private readonly IVKContractNegotiator _negotiator = VKGuard.NotNull(negotiator);
    private readonly IVKContractProjector _projector = VKGuard.NotNull(projector);
    private readonly IVKMaterializationValidator _validator = VKGuard.NotNull(validator);
    private readonly IVKMaterializationBinder _binder = VKGuard.NotNull(binder);
    private readonly IVKMaterializationRetryPolicy _retryPolicy = VKGuard.NotNull(retryPolicy);
    private readonly TimeProvider _timeProvider = VKGuard.NotNull(timeProvider);
    private readonly VKMaterializationOptions _materializationOptions = VKGuard.NotNull(materializationOptions).Value;
    private readonly ILogger<DefaultOutputContractOrchestrator> _logger = VKGuard.NotNull(logger);

    public async Task<VKResult<VKAIEidosPreparationResult>> PrepareAsync(
        VKAIEidosRequestArgs requestArgs,
        VKChatArgs? chatArgs = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(requestArgs);
        cancellationToken.ThrowIfCancellationRequested();

        var contract = await _schemaResolver.ResolveFromArgsAsync(requestArgs, cancellationToken).ConfigureAwait(false);
        if (contract is null)
        {
            _logger.ContractNotFound();
            return VKResult.Failure<VKAIEidosPreparationResult>(VKAIEidosErrors.Schema.SchemaNotFound);
        }

        var effectiveChatArgs = chatArgs ?? new VKChatArgs();
        var provider = effectiveChatArgs.Provider ?? VKAIModelIds.ResolveProvider(effectiveChatArgs.ModelId);
        var capabilities = _capabilityDetector.DetectCapabilities(provider, effectiveChatArgs.ModelId);
        var negotiation = _negotiator.Negotiate(contract, capabilities, requestArgs.PreferredMode);
        var projectedChatArgs = _projector.ApplyProjection(effectiveChatArgs, contract, negotiation.SelectedMode);

        string? headerInstruction = null;
        string? tailInstruction = null;
        if (negotiation.SelectedMode == VKAIEidosExpressionMode.PromptJson)
        {
            headerInstruction = _projector.GetHeaderProtocolInstruction();
            tailInstruction = _projector.GetTailSchemaInstruction(contract);
        }

        _logger.ContractPrepared(contract.ContractName, contract.Version, negotiation.SelectedMode);

        return VKResult.Success(new VKAIEidosPreparationResult
        {
            Contract = contract,
            Negotiation = negotiation,
            ProjectedChatArgs = projectedChatArgs,
            HeaderInstruction = headerInstruction,
            TailInstruction = tailInstruction
        });
    }

    public VKResult<VKMaterializationEnvelope<T>> Materialize<T>(
        string rawResponse,
        VKAIEidosResponseContract contract,
        VKAIEidosNegotiationResult? negotiation = null,
        VKMaterializationToleranceMode? toleranceMode = null) where T : class
    {
        VKGuard.NotNull(contract);

        var startTimestamp = _timeProvider.GetTimestamp();
        var effectiveMode = negotiation?.SelectedMode ?? VKAIEidosExpressionMode.StructuredOutput;
        var effectiveTolerance = toleranceMode ?? _materializationOptions.ToleranceMode;

        var prepareResult = ExtractAndValidate(rawResponse, contract, effectiveMode, startTimestamp);
        if (prepareResult.IsFailure)
        {
            return VKResult.Failure<VKMaterializationEnvelope<T>>(prepareResult.Errors);
        }

        var bindResult = _binder.Bind<T>(prepareResult.Value, effectiveTolerance);
        if (bindResult.IsFailure)
        {
            var failDurationMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.MaterializationBindingFailed(contract.ContractName, contract.Version, bindResult.FirstError.Code, failDurationMs);
            return VKResult.Failure<VKMaterializationEnvelope<T>>(bindResult.Errors);
        }

        var durationMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
        _logger.MaterializationSucceeded(contract.ContractName, contract.Version, effectiveMode, durationMs);

        return VKResult.Success(VKMaterializationEnvelopeFactory.Create(
            bindResult.Value,
            prepareResult.Value,
            effectiveMode,
            effectiveMode,
            contract,
            [],
            [],
            0,
            effectiveTolerance,
            durationMs));
    }

    public VKResult<VKMaterializationEnvelope<object>> Materialize(
        string rawResponse,
        Type targetType,
        VKAIEidosResponseContract contract,
        VKAIEidosNegotiationResult? negotiation = null,
        VKMaterializationToleranceMode? toleranceMode = null)
    {
        VKGuard.NotNull(targetType);
        VKGuard.NotNull(contract);

        var startTimestamp = _timeProvider.GetTimestamp();
        var effectiveMode = negotiation?.SelectedMode ?? VKAIEidosExpressionMode.StructuredOutput;
        var effectiveTolerance = toleranceMode ?? _materializationOptions.ToleranceMode;

        var prepareResult = ExtractAndValidate(rawResponse, contract, effectiveMode, startTimestamp);
        if (prepareResult.IsFailure)
        {
            return VKResult.Failure<VKMaterializationEnvelope<object>>(prepareResult.Errors);
        }

        var bindResult = _binder.Bind(prepareResult.Value, targetType, effectiveTolerance);
        if (bindResult.IsFailure)
        {
            var failDurationMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.MaterializationBindingFailed(contract.ContractName, contract.Version, bindResult.FirstError.Code, failDurationMs);
            return VKResult.Failure<VKMaterializationEnvelope<object>>(bindResult.Errors);
        }

        var durationMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
        _logger.MaterializationSucceeded(contract.ContractName, contract.Version, effectiveMode, durationMs);

        return VKResult.Success(VKMaterializationEnvelopeFactory.Create(
            bindResult.Value,
            prepareResult.Value,
            effectiveMode,
            effectiveMode,
            contract,
            [],
            [],
            0,
            effectiveTolerance,
            durationMs));
    }

    private VKResult<string> ExtractAndValidate(
        string rawResponse,
        VKAIEidosResponseContract contract,
        VKAIEidosExpressionMode effectiveMode,
        long startTimestamp)
    {
        if (string.IsNullOrWhiteSpace(rawResponse))
        {
            var emptyMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.MaterializationEmptyPayload(contract.ContractName, contract.Version, emptyMs);
            return VKResult.Failure<string>(VKAIEidosErrors.Materialization.EmptyPayload);
        }

        var candidate = _materializationOptions.AutoExtractMarkdownJson
            ? _binder.ExtractJsonBlock(rawResponse)
            : rawResponse.Trim();

        if (_materializationOptions.EnableLocalSyntaxRepair)
        {
            candidate = JsonBlockExtractor.RepairLocalJsonSyntax(candidate);
        }

        if (string.IsNullOrWhiteSpace(candidate))
        {
            var emptyMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.MaterializationEmptyPayload(contract.ContractName, contract.Version, emptyMs);
            return VKResult.Failure<string>(VKAIEidosErrors.Materialization.EmptyPayload);
        }

        var validationResult = _validator.Validate(candidate, contract.Schema);
        if (validationResult.IsFailure)
        {
            var errMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.MaterializationValidationFailed(contract.ContractName, contract.Version, validationResult.Errors.Count(), errMs);
            return VKResult.Failure<string>(validationResult.Errors);
        }

        if (!validationResult.Value.IsValid)
        {
            var valMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.MaterializationValidationFailed(contract.ContractName, contract.Version, validationResult.Value.Errors.Count, valMs);

            var decision = _retryPolicy.Evaluate(0, validationResult.Value, contract.Schema, effectiveMode, _materializationOptions);
            var summary = string.Join("; ", validationResult.Value.ErrorMessages);
            var validationError = VKAIEidosErrors.Materialization.ValidationFailed(summary);
            if (!string.IsNullOrWhiteSpace(decision.CorrectivePrompt))
            {
                validationError = validationError.WithMetadata(new Dictionary<string, object>
                {
                    [VKAIErrors.AdvisoryCorrectivePromptMetadataKey] = decision.CorrectivePrompt
                });
            }

            return VKResult.Failure<string>(validationError);
        }

        return VKResult.Success(candidate);
    }
}
