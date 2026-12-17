using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Common.Diagnostics;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.EfferentGuardrails.Diagnostics.Internal;

[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class EfferentGuardrailsDiagnostics
{
    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.EfferentGuardrails + 1,
        Level = LogLevel.Warning,
        Message = "Output content moderation check failed with error code {ErrorCode}.")]
    public static partial void ContentModerationCheckFailed(ILogger logger, string errorCode);

    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.EfferentGuardrails + 2,
        Level = LogLevel.Warning,
        Message = "Output content violation detected: {Reason}")]
    public static partial void ContentViolationDetected(ILogger logger, string reason);

    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.EfferentGuardrails + 3,
        Level = LogLevel.Warning,
        Message = "Output PII filtering failed with error code {ErrorCode}.")]
    public static partial void PrivacyFilteringFailed(ILogger logger, string errorCode);

    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.EfferentGuardrails + 4,
        Level = LogLevel.Information,
        Message = "Egress guardrail sanitized or modified the response content.")]
    public static partial void ResponseContentModified(ILogger logger);
}
