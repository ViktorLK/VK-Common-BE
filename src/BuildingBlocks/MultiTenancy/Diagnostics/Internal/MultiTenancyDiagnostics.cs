using Microsoft.Extensions.Logging;
using System;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Diagnostics.Internal;

/// <summary>
/// Provides centralized diagnostics and telemetry for the MultiTenancy core block.
/// </summary>
[VKBlockDiagnostics<VKMultiTenancyBlock>]
internal static partial class MultiTenancyDiagnostics
{
    // ActivitySource and Meter are generated automatically.

    // --- Merged from MultiTenancyLog ---
    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Tenant '{TenantId}' successfully resolved and validated.")]
    public static partial void LogTenantResolved(this ILogger logger, string tenantId);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Tenant '{TenantId}' could not be found or is inactive.")]
    public static partial void LogTenantNotFound(this ILogger logger, string tenantId);

    [LoggerMessage(
        Level = LogLevel.Debug,
        Message = "Current TenantContext set to '{TenantId}'.")]
    public static partial void LogTenantContextSet(this ILogger logger, string tenantId);
}
