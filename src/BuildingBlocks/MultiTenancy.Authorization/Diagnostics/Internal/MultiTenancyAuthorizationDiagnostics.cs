using Microsoft.Extensions.Logging;
using System;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Authorization.Diagnostics.Internal;

/// <summary>
/// Defines diagnostics instrumentation for the Multi-Tenancy Authorization integration.
/// </summary>
[VKBlockDiagnostics<VKMultiTenancyAuthorizationBlock>]
internal static partial class MultiTenancyAuthorizationDiagnostics
{
    private static Counter<long>? _featureCheckCounter;

    // OR.01: Use lazy initialization or static constructor for instruments to ensure Meter is initialized by Source Generator
    private static Counter<long> FeatureCheckCounter => _featureCheckCounter ??=
        Meter!.CreateCounter<long>(MultiTenancyAuthorizationDiagnosticsConstants.Meters.FeatureCheckCount);

    /// <summary>
    /// Records an occurrence of a tenant feature authorization check.
    /// </summary>
    public static void RecordFeatureCheck(string result, string featureName, string? tenantId)
    {
        if (!FeatureCheckCounter.Enabled)
            return;

        TagList tags = new()
        {
            { MultiTenancyAuthorizationDiagnosticsConstants.Tags.VKResult, result },
            { MultiTenancyAuthorizationDiagnosticsConstants.Tags.FeatureName, featureName }
        };

        if (tenantId is not null)
        {
            tags.Add(MultiTenancyAuthorizationDiagnosticsConstants.Tags.TenantId, tenantId);
        }

        FeatureCheckCounter.Add(1, tags);
    }

    // --- Merged from MultiTenancyAuthorizationLog ---
    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Tenant access GRANTED for tenant '{TenantId}'. (Feature: {Feature})")]
    public static partial void LogTenantAccessGranted(this ILogger logger, string tenantId, string feature);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Tenant access DENIED for tenant '{TenantId}'. (Feature: {Feature}, Reason: {Reason})")]
    public static partial void LogTenantAccessDenied(this ILogger logger, string tenantId, string feature, string reason);

    [LoggerMessage(
        Level = LogLevel.Critical,
        Message = "CROSS-TENANT access attempt detected! User belongs to tenant '{UserTenantId}' but tried to access tenant '{TargetTenantId}'.")]
    public static partial void LogCrossTenantAccessAttempt(this ILogger logger, string userTenantId, string targetTenantId);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Tenant feature authorization {VKResult} for feature '{Feature}' (Tenant: {TenantId})")]
    public static partial void LogFeatureAuthorization(
        this ILogger logger,
        string vkResult,
        string feature,
        string? tenantId);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Tenant feature authorization FAILED for feature '{Feature}': {Reason} (Tenant: {TenantId})")]
    public static partial void LogFeatureAuthorizationFailed(
        this ILogger logger,
        string feature,
        string reason,
        string? tenantId);
}
