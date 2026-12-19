using Microsoft.Extensions.Logging;
using System;
using VK.Blocks.Core;

namespace VK.Blocks.Infrastructure.Diagnostics.Internal;

/// <summary>
/// Diagnostic source for the Infrastructure block.
/// </summary>
[VKBlockDiagnostics<VKInfrastructureBlock>]
internal static partial class InfrastructureDiagnostics
{

    // --- Merged from InfrastructureLog ---
    [LoggerMessage(
        EventId = 100,
        Level = LogLevel.Information,
        Message = "Infrastructure block initialized with identifier: {Identifier}")]
    public static partial void InfrastructureInitialized(ILogger logger, string identifier);
}
