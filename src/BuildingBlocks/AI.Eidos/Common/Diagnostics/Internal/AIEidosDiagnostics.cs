using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Common.Diagnostics.Internal;

[VKBlockDiagnostics<VKAIEidosBlock>]
internal static partial class AIEidosDiagnostics
{
    [LoggerMessage(
        EventId = 81001,
        Level = LogLevel.Debug,
        Message = "Prepared output contract {ContractName} (v{Version}) in {ExpressionMode} mode.")]
    public static partial void ContractPrepared(
        this ILogger logger,
        string contractName,
        string version,
        VKAIEidosExpressionMode expressionMode);

    [LoggerMessage(
        EventId = 81002,
        Level = LogLevel.Warning,
        Message = "Output contract resolution failed; no matching contract found.")]
    public static partial void ContractNotFound(this ILogger logger);

    [LoggerMessage(
        EventId = 81003,
        Level = LogLevel.Debug,
        Message = "Materialized output contract {ContractName} (v{Version}) in {ExpressionMode} mode within {DurationMs}ms.")]
    public static partial void MaterializationSucceeded(
        this ILogger logger,
        string contractName,
        string version,
        VKAIEidosExpressionMode expressionMode,
        long durationMs);

    [LoggerMessage(
        EventId = 81004,
        Level = LogLevel.Warning,
        Message = "Materialization failed schema validation for contract {ContractName} (v{Version}) with {ErrorCount} error(s) in {DurationMs}ms.")]
    public static partial void MaterializationValidationFailed(
        this ILogger logger,
        string contractName,
        string version,
        int errorCount,
        long durationMs);

    [LoggerMessage(
        EventId = 81005,
        Level = LogLevel.Warning,
        Message = "Materialization binding failed for contract {ContractName} (v{Version}) with error {ErrorCode} in {DurationMs}ms.")]
    public static partial void MaterializationBindingFailed(
        this ILogger logger,
        string contractName,
        string version,
        string errorCode,
        long durationMs);

    [LoggerMessage(
        EventId = 81006,
        Level = LogLevel.Warning,
        Message = "Materialization received empty JSON payload for contract {ContractName} (v{Version}) in {DurationMs}ms.")]
    public static partial void MaterializationEmptyPayload(
        this ILogger logger,
        string contractName,
        string version,
        long durationMs);
}
