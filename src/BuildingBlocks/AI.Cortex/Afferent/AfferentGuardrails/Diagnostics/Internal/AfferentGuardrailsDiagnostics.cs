using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentGuardrails.Diagnostics.Internal;

[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class AfferentGuardrailsDiagnostics
{
    [LoggerMessage(
        EventId = VKAfferentGuardrailsDiagnosticsConstants.GuardrailsPipelineStartedEventId,
        Level = LogLevel.Information,
        Message = "Ingress Guardrails stage initiated for TenantId: {TenantId}, UserId: {UserId}.")]
    public static partial void GuardrailsPipelineStarted(ILogger logger, string tenantId, string userId);

    [LoggerMessage(
        EventId = VKAfferentGuardrailsDiagnosticsConstants.GuardrailsPipelineCompletedEventId,
        Level = LogLevel.Information,
        Message = "Ingress Guardrails stage successfully completed.")]
    public static partial void GuardrailsPipelineCompleted(ILogger logger);

    [LoggerMessage(
        EventId = VKAfferentGuardrailsDiagnosticsConstants.GuardrailsViolationDetectedEventId,
        Level = LogLevel.Warning,
        Message = "Ingress Guardrails violation detected! Type: {ViolationType}, Reason: {Reason}")]
    public static partial void GuardrailsViolationDetected(ILogger logger, string violationType, string reason);

    [LoggerMessage(
        EventId = VKAfferentGuardrailsDiagnosticsConstants.ContentModerationCheckFailedEventId,
        Level = LogLevel.Warning,
        Message = "Ingress content moderation check failed with error code {ErrorCode}.")]
    public static partial void ContentModerationCheckFailed(ILogger logger, string errorCode);

    [LoggerMessage(
        EventId = VKAfferentGuardrailsDiagnosticsConstants.InjectionDetectionFailedEventId,
        Level = LogLevel.Warning,
        Message = "Ingress prompt injection detection failed with error code {ErrorCode}.")]
    public static partial void InjectionDetectionFailed(ILogger logger, string errorCode);

    [LoggerMessage(
        EventId = VKAfferentGuardrailsDiagnosticsConstants.PrivacyFilteringFailedEventId,
        Level = LogLevel.Warning,
        Message = "Ingress PII filtering failed with error code {ErrorCode}.")]
    public static partial void PrivacyFilteringFailed(ILogger logger, string errorCode);

    [LoggerMessage(
        EventId = VKAfferentGuardrailsDiagnosticsConstants.UserInputModifiedEventId,
        Level = LogLevel.Information,
        Message = "Ingress guardrail modified user input.")]
    public static partial void UserInputModified(ILogger logger);
}
