using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Common.Diagnostics.Internal;

[VKBlockDiagnostics<VKAIEidosBlock>]
internal static partial class AIEidosDiagnostics
{
    private static readonly Counter<long> _negotiationModeCounter;
    private static readonly Counter<long> _validationErrorsCounter;
    private static readonly Histogram<double> _validationDurationHistogram;
    private static readonly Counter<long> _bindingErrorsCounter;

    static AIEidosDiagnostics()
    {
        _negotiationModeCounter = Meter.CreateCounter<long>(
            VKAIEidosDiagnosticsConstants.Metrics.NegotiationMode,
            "negotiations",
            "Total AI.Eidos contract negotiations by selected expression mode");

        _validationErrorsCounter = Meter.CreateCounter<long>(
            VKAIEidosDiagnosticsConstants.Metrics.ValidationErrors,
            "errors",
            "Total AI.Eidos schema validation failures");

        _validationDurationHistogram = Meter.CreateHistogram<double>(
            VKAIEidosDiagnosticsConstants.Metrics.ValidationDuration,
            "ms",
            "Duration of AI.Eidos materialization validation in milliseconds");

        _bindingErrorsCounter = Meter.CreateCounter<long>(
            VKAIEidosDiagnosticsConstants.Metrics.BindingErrors,
            "errors",
            "Total AI.Eidos DTO binding failures");
    }

    internal static Activity? StartActivity(string name) => Source.StartActivity(name);

    internal static string GetTraceId() => Activity.Current?.TraceId.ToString() ?? "none";

    internal static void RecordNegotiation(string contractName, string contractVersion, VKAIEidosExpressionMode mode)
    {
        _negotiationModeCounter.Add(1, new TagList
        {
            { VKAIEidosDiagnosticsConstants.Tags.ContractName, contractName },
            { VKAIEidosDiagnosticsConstants.Tags.ContractVersion, contractVersion },
            { VKAIEidosDiagnosticsConstants.Tags.Mode, mode.ToString() }
        });
    }

    internal static void RecordValidation(string contractName, bool isValid, double durationMs, string? errorCategory = null)
    {
        var tags = new TagList
        {
            { VKAIEidosDiagnosticsConstants.Tags.ContractName, contractName },
            { VKAIEidosDiagnosticsConstants.Tags.IsValid, isValid }
        };

        _validationDurationHistogram.Record(durationMs, tags);

        if (!isValid)
        {
            _validationErrorsCounter.Add(1, new TagList
            {
                { VKAIEidosDiagnosticsConstants.Tags.ContractName, contractName },
                { VKAIEidosDiagnosticsConstants.Tags.ErrorCategory, errorCategory ?? "Unknown" }
            });
        }
    }

    internal static void RecordBindingError(string contractName, string errorCode)
    {
        _bindingErrorsCounter.Add(1, new TagList
        {
            { VKAIEidosDiagnosticsConstants.Tags.ContractName, contractName },
            { VKAIEidosDiagnosticsConstants.Tags.ErrorCode, errorCode }
        });
    }

    [LoggerMessage(
        EventId = 81001,
        Level = LogLevel.Debug,
        Message = "Prepared output contract {ContractName} (v{Version}) in {ExpressionMode} mode. TraceId: {TraceId}")]
    public static partial void ContractPrepared(
        this ILogger logger,
        string contractName,
        string version,
        VKAIEidosExpressionMode expressionMode,
        string traceId);

    [LoggerMessage(
        EventId = 81002,
        Level = LogLevel.Warning,
        Message = "Output contract resolution failed; no matching contract found. TraceId: {TraceId}")]
    public static partial void ContractNotFound(this ILogger logger, string traceId);

    [LoggerMessage(
        EventId = 81003,
        Level = LogLevel.Debug,
        Message = "Materialized output contract {ContractName} (v{Version}) in {ExpressionMode} mode within {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void MaterializationSucceeded(
        this ILogger logger,
        string contractName,
        string version,
        VKAIEidosExpressionMode expressionMode,
        long durationMs,
        string traceId);

    [LoggerMessage(
        EventId = 81004,
        Level = LogLevel.Warning,
        Message = "Materialization failed schema validation for contract {ContractName} (v{Version}) with {ErrorCount} error(s) in {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void MaterializationValidationFailed(
        this ILogger logger,
        string contractName,
        string version,
        int errorCount,
        long durationMs,
        string traceId);

    [LoggerMessage(
        EventId = 81005,
        Level = LogLevel.Warning,
        Message = "Materialization binding failed for contract {ContractName} (v{Version}) with error {ErrorCode} in {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void MaterializationBindingFailed(
        this ILogger logger,
        string contractName,
        string version,
        string errorCode,
        long durationMs,
        string traceId);

    [LoggerMessage(
        EventId = 81006,
        Level = LogLevel.Warning,
        Message = "Materialization received empty JSON payload for contract {ContractName} (v{Version}) in {DurationMs}ms. TraceId: {TraceId}")]
    public static partial void MaterializationEmptyPayload(
        this ILogger logger,
        string contractName,
        string version,
        long durationMs,
        string traceId);

    [LoggerMessage(
        EventId = 81007,
        Level = LogLevel.Warning,
        Message = "Output contract negotiation failed for {ContractName} (v{Version}) with error {ErrorCode}. TraceId: {TraceId}")]
    public static partial void ContractNegotiationFailed(
        this ILogger logger,
        string contractName,
        string version,
        string errorCode,
        string traceId);

    [LoggerMessage(
        EventId = 81008,
        Level = LogLevel.Warning,
        Message = "Output contract projection failed for {ContractName} (v{Version}) in {ExpressionMode} mode with error {ErrorCode}. TraceId: {TraceId}")]
    public static partial void ContractProjectionFailed(
        this ILogger logger,
        string contractName,
        string version,
        VKAIEidosExpressionMode expressionMode,
        string errorCode,
        string traceId);
}
