using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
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
    TimeProvider timeProvider,
    VKMaterializationOptions materializationOptions,
    ILogger<DefaultOutputContractOrchestrator> logger) : IVKOutputContractOrchestrator
{
    private readonly IVKSchemaResolver _schemaResolver = VKGuard.NotNull(schemaResolver);
    private readonly IVKProviderCapabilityDetector _capabilityDetector = VKGuard.NotNull(capabilityDetector);
    private readonly IVKContractNegotiator _negotiator = VKGuard.NotNull(negotiator);
    private readonly IVKContractProjector _projector = VKGuard.NotNull(projector);
    private readonly IVKMaterializationValidator _validator = VKGuard.NotNull(validator);
    private readonly IVKMaterializationBinder _binder = VKGuard.NotNull(binder);
    private readonly TimeProvider _timeProvider = VKGuard.NotNull(timeProvider);
    private readonly VKMaterializationOptions _materializationOptions = VKGuard.NotNull(materializationOptions);
    private readonly ILogger<DefaultOutputContractOrchestrator> _logger = VKGuard.NotNull(logger);

    public async Task<VKResult<VKAIEidosPreparationResult>> PrepareAsync(
        VKAIEidosRequestArgs requestArgs,
        VKChatArgs? chatArgs = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(requestArgs);
        cancellationToken.ThrowIfCancellationRequested();

        var traceId = AIEidosDiagnostics.GetTraceId();
        var contract = await _schemaResolver.ResolveFromArgsAsync(requestArgs, cancellationToken).ConfigureAwait(false);
        if (contract is null)
        {
            _logger.ContractNotFound(traceId);
            return VKResult.Failure<VKAIEidosPreparationResult>(VKAIEidosErrors.Schema.SchemaNotFound);
        }

        var effectiveChatArgs = chatArgs ?? new VKChatArgs();
        VKNegotiationResult negotiation;
        using (AIEidosDiagnostics.StartActivity(VKAIEidosDiagnosticsConstants.NegotiationActivity))
        {
            // Explicit provider only — never infer provider from model-name substrings (EID-03 / AIB-04).
            var capabilities = _capabilityDetector.DetectCapabilities(effectiveChatArgs.Provider, effectiveChatArgs.ModelId);
            var negotiationResult = _negotiator.Negotiate(contract, capabilities, requestArgs.PreferredMode);
            if (negotiationResult.IsFailure)
            {
                _logger.ContractNegotiationFailed(contract.ContractName, contract.Version, negotiationResult.FirstError.Code, traceId);
                return VKResult.Failure<VKAIEidosPreparationResult>(negotiationResult.Errors);
            }

            negotiation = negotiationResult.Value;
            AIEidosDiagnostics.RecordNegotiation(contract.ContractName, contract.Version, negotiation.SelectedMode);
        }

        VKNegotiationProjection projection;
        using (AIEidosDiagnostics.StartActivity(VKAIEidosDiagnosticsConstants.ProjectionActivity))
        {
            var projectionResult = _projector.Project(effectiveChatArgs, contract, negotiation.SelectedMode);
            if (projectionResult.IsFailure)
            {
                _logger.ContractProjectionFailed(contract.ContractName, contract.Version, negotiation.SelectedMode, projectionResult.FirstError.Code, traceId);
                return VKResult.Failure<VKAIEidosPreparationResult>(projectionResult.Errors);
            }

            projection = projectionResult.Value;
        }

        _logger.ContractPrepared(contract.ContractName, contract.Version, negotiation.SelectedMode, traceId);

        return VKResult.Success(new VKAIEidosPreparationResult
        {
            Contract = contract,
            Negotiation = negotiation,
            ProjectedChatArgs = projection.ProjectedChatArgs,
            HeaderInstruction = projection.HeaderInstruction,
            TailInstruction = projection.TailInstruction
        });
    }

    public VKResult<VKMaterializationEnvelope<T>> Materialize<T>(
        string rawResponse,
        VKAIEidosResponseContract contract,
        VKNegotiationResult? negotiation = null,
        VKMaterializationToleranceMode? toleranceMode = null) where T : class
    {
        VKGuard.NotNull(contract);

        var startTimestamp = _timeProvider.GetTimestamp();
        var effectiveMode = negotiation?.SelectedMode ?? VKAIEidosExpressionMode.StructuredOutput;
        var effectiveTolerance = toleranceMode ?? _materializationOptions.ToleranceMode;
        var traceId = AIEidosDiagnostics.GetTraceId();

        var prepareResult = ExtractAndValidate(rawResponse, contract, effectiveTolerance, startTimestamp, traceId);
        if (prepareResult.IsFailure)
        {
            return VKResult.Failure<VKMaterializationEnvelope<T>>(prepareResult.Errors);
        }

        VKResult<T> bindResult;
        using (AIEidosDiagnostics.StartActivity(VKAIEidosDiagnosticsConstants.BindingActivity))
        {
            bindResult = _binder.Bind<T>(prepareResult.Value, effectiveTolerance);
        }

        if (bindResult.IsFailure)
        {
            var failDurationMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            AIEidosDiagnostics.RecordBindingError(contract.ContractName, bindResult.FirstError.Code);
            _logger.MaterializationBindingFailed(contract.ContractName, contract.Version, bindResult.FirstError.Code, failDurationMs, traceId);
            return VKResult.Failure<VKMaterializationEnvelope<T>>(bindResult.Errors);
        }

        var durationMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
        _logger.MaterializationSucceeded(contract.ContractName, contract.Version, effectiveMode, durationMs, traceId);

        return VKResult.Success(CreateEnvelope(
            bindResult.Value,
            prepareResult.Value,
            effectiveMode,
            contract,
            effectiveTolerance,
            durationMs));
    }

    public VKResult<VKMaterializationEnvelope<object>> Materialize(
        string rawResponse,
        Type targetType,
        VKAIEidosResponseContract contract,
        VKNegotiationResult? negotiation = null,
        VKMaterializationToleranceMode? toleranceMode = null)
    {
        VKGuard.NotNull(targetType);
        VKGuard.NotNull(contract);

        var startTimestamp = _timeProvider.GetTimestamp();
        var effectiveMode = negotiation?.SelectedMode ?? VKAIEidosExpressionMode.StructuredOutput;
        var effectiveTolerance = toleranceMode ?? _materializationOptions.ToleranceMode;
        var traceId = AIEidosDiagnostics.GetTraceId();

        var prepareResult = ExtractAndValidate(rawResponse, contract, effectiveTolerance, startTimestamp, traceId);
        if (prepareResult.IsFailure)
        {
            return VKResult.Failure<VKMaterializationEnvelope<object>>(prepareResult.Errors);
        }

        VKResult<object> bindResult;
        using (AIEidosDiagnostics.StartActivity(VKAIEidosDiagnosticsConstants.BindingActivity))
        {
            bindResult = _binder.Bind(prepareResult.Value, targetType, effectiveTolerance);
        }

        if (bindResult.IsFailure)
        {
            var failDurationMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            AIEidosDiagnostics.RecordBindingError(contract.ContractName, bindResult.FirstError.Code);
            _logger.MaterializationBindingFailed(contract.ContractName, contract.Version, bindResult.FirstError.Code, failDurationMs, traceId);
            return VKResult.Failure<VKMaterializationEnvelope<object>>(bindResult.Errors);
        }

        var durationMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
        _logger.MaterializationSucceeded(contract.ContractName, contract.Version, effectiveMode, durationMs, traceId);

        return VKResult.Success(CreateEnvelope(
            bindResult.Value,
            prepareResult.Value,
            effectiveMode,
            contract,
            effectiveTolerance,
            durationMs));
    }

    private static VKMaterializationEnvelope<T> CreateEnvelope<T>(
        T model,
        string rawContent,
        VKAIEidosExpressionMode effectiveMode,
        VKAIEidosResponseContract contract,
        VKMaterializationToleranceMode toleranceMode,
        long durationMs) where T : class
    {
        return new VKMaterializationEnvelope<T>
        {
            Model = model,
            RawContent = rawContent,
            ExpressionMode = effectiveMode,
            ContractVersion = contract.Version,
            Metadata = new VKMaterializationMetadata
            {
                EffectiveMode = effectiveMode,
                ToleranceMode = toleranceMode,
                DurationMs = Math.Max(0, durationMs)
            }
        };
    }

    private VKResult<string> ExtractAndValidate(
        string rawResponse,
        VKAIEidosResponseContract contract,
        VKMaterializationToleranceMode effectiveTolerance,
        long startTimestamp,
        string traceId)
    {
        if (!Enum.IsDefined(effectiveTolerance))
        {
            return VKResult.Failure<string>(VKAIEidosErrors.Binding.ToleranceModeNotSupported(effectiveTolerance));
        }

        if (string.IsNullOrWhiteSpace(rawResponse))
        {
            var emptyMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.MaterializationEmptyPayload(contract.ContractName, contract.Version, emptyMs, traceId);
            return VKResult.Failure<string>(VKAIEidosErrors.Materialization.EmptyPayload);
        }

        var candidate = effectiveTolerance == VKMaterializationToleranceMode.Lenient
            ? JsonBlockExtractor.RepairLocalJsonSyntax(rawResponse, _materializationOptions.AutoExtractMarkdownJson)
            : _materializationOptions.AutoExtractMarkdownJson
                ? JsonBlockExtractor.ExtractJsonBlock(rawResponse)
                : rawResponse.Trim();

        if (string.IsNullOrWhiteSpace(candidate))
        {
            var emptyMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.MaterializationEmptyPayload(contract.ContractName, contract.Version, emptyMs, traceId);
            return VKResult.Failure<string>(VKAIEidosErrors.Materialization.EmptyPayload);
        }

        using var validationActivity = AIEidosDiagnostics.StartActivity(VKAIEidosDiagnosticsConstants.ValidationActivity);
        var valStart = _timeProvider.GetTimestamp();
        var validationResult = _validator.Validate(candidate, contract.Schema);
        var valDurationMs = _timeProvider.GetElapsedTime(valStart).TotalMilliseconds;

        if (validationResult.IsFailure)
        {
            var totalErrMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            AIEidosDiagnostics.RecordValidation(contract.ContractName, isValid: false, valDurationMs, "SchemaError");
            _logger.MaterializationValidationFailed(contract.ContractName, contract.Version, validationResult.Errors.Count(), totalErrMs, traceId);
            return VKResult.Failure<string>(validationResult.Errors);
        }

        if (!validationResult.Value.IsValid)
        {
            var totalValMs = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            var firstCategory = validationResult.Value.Errors.FirstOrDefault()?.Category.ToString();
            AIEidosDiagnostics.RecordValidation(contract.ContractName, isValid: false, valDurationMs, firstCategory);
            _logger.MaterializationValidationFailed(contract.ContractName, contract.Version, validationResult.Value.Errors.Count, totalValMs, traceId);

            var summary = string.Join("; ", validationResult.Value.ErrorMessages);
            return VKResult.Failure<string>(VKAIEidosErrors.Materialization.ValidationFailed(summary));
        }

        AIEidosDiagnostics.RecordValidation(contract.ContractName, isValid: true, valDurationMs);
        return VKResult.Success(candidate);
    }
}
