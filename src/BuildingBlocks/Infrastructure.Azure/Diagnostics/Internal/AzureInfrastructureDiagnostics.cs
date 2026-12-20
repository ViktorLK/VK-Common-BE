using Microsoft.Extensions.Logging;
using System;
using VK.Blocks.Core;

namespace VK.Blocks.Infrastructure.Azure.Diagnostics.Internal;

/// <summary>
/// Diagnostic definitions for the Azure Infrastructure block following BB.04.
/// </summary>
[VKBlockDiagnostics<VKInfrastructureAzureBlock>]
internal static partial class AzureInfrastructureDiagnostics
{

    // --- Merged from AzureInfrastructureLog ---
    [LoggerMessage(
        EventId = 200,
        Level = LogLevel.Information,
        Message = "Azure Infrastructure initialized with Region: {Region}")]
    public static partial void InfrastructureInitialized(ILogger logger, string? region);
}
