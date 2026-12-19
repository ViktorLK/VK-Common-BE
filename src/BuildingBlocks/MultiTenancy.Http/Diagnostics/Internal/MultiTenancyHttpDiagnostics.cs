using Microsoft.Extensions.Logging;
using System;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Http.Diagnostics.Internal;

/// <summary>
/// Defines diagnostics instrumentation for the Multi-Tenancy HTTP integration.
/// </summary>
[VKBlockDiagnostics<VKMultiTenancyHttpBlock>]
internal static partial class MultiTenancyHttpDiagnostics
{
    private static readonly Counter<long> _propagationCounter =
        Meter!.CreateCounter<long>(MultiTenancyHttpDiagnosticsConstants.Meters.PropagationCount);

    /// <summary>
    /// Records an occurrence of a tenant ID propagation in an HTTP request.
    /// </summary>
    public static void RecordPropagation(string tenantId, string? requestUri)
    {
        if (!_propagationCounter.Enabled)
        {
            return;
        }

        TagList tags = new()
        {
            { MultiTenancyHttpDiagnosticsConstants.Tags.TenantId, tenantId }
        };

        if (requestUri is not null)
        {
            tags.Add(MultiTenancyHttpDiagnosticsConstants.Tags.RequestUri, requestUri);
        }

        _propagationCounter.Add(1, tags);
    }

    // --- Merged from MultiTenancyHttpLog ---
    [LoggerMessage(
        EventId = 2001,
        Level = LogLevel.Debug,
        Message = "Propagating tenant ID '{TenantId}' via header 'X-Tenant-Id' to {RequestUri}")]
    public static partial void LogTenantPropagation(
        this ILogger logger,
        string tenantId,
        string? requestUri);

    [LoggerMessage(
        EventId = 2002,
        Level = LogLevel.Trace,
        Message = "Skipping tenant propagation for {RequestUri}: No tenant resolved or header already exists.")]
    public static partial void LogPropagationSkipped(
        this ILogger logger,
        string? requestUri);
}
