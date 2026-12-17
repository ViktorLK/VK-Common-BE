using System;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentTokenics.Diagnostics.Internal;

[VKBlockDiagnostics<VKAICortexBlock>]
internal static partial class AfferentTokenicsDiagnostics
{
    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.AfferentTokenics + 1,
        Level = LogLevel.Warning,
        Message = "User input length {Length} exceeds maximum allowed character limit {Limit}.")]
    public static partial void CharacterLimitExceeded(ILogger logger, int length, int limit);

    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.AfferentTokenics + 2,
        Level = LogLevel.Error,
        Message = "Failed to count tokens for user input.")]
    public static partial void TokenCountingFailed(ILogger logger, Exception ex);

    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.AfferentTokenics + 3,
        Level = LogLevel.Warning,
        Message = "User input token count {Count} exceeds budget limit {Limit}.")]
    public static partial void TokenBudgetExceeded(ILogger logger, int count, int limit);

    [LoggerMessage(
        EventId = VKCortexDiagnosticOffsets.AfferentTokenics + 4,
        Level = LogLevel.Warning,
        Message = "User input token count {Count} is approaching budget limit {Limit} (Usage: {Ratio:P}).")]
    public static partial void TokenBudgetWarning(ILogger logger, int count, int limit, float ratio);
}
