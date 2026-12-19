using Microsoft.Extensions.Logging;
using System;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Web.Diagnostics.Internal;

/// <summary>
/// Provides centralized diagnostics and telemetry for the MultiTenancy.Web block.
/// </summary>
[VKBlockDiagnostics<VKMultiTenancyWebBlock>]
internal static partial class MultiTenancyDiagnostics
{
    private static readonly Counter<long> _resolutionSuccessCounter;
    private static readonly Counter<long> _resolutionFailureCounter;
    private static readonly Histogram<double> _resolutionDurationRecorder;

    static MultiTenancyDiagnostics()
    {
        _resolutionSuccessCounter = Meter.CreateCounter<long>(
            MultiTenancyDiagnosticsConstants.ResolutionSuccessCounterName,
            description: MultiTenancyDiagnosticsConstants.ResolutionSuccessCounterDescription);

        _resolutionFailureCounter = Meter.CreateCounter<long>(
            MultiTenancyDiagnosticsConstants.ResolutionFailureCounterName,
            description: MultiTenancyDiagnosticsConstants.ResolutionFailureCounterDescription);

        _resolutionDurationRecorder = Meter.CreateHistogram<double>(
            MultiTenancyDiagnosticsConstants.ResolutionDurationName,
            unit: MultiTenancyDiagnosticsConstants.ResolutionDurationUnit,
            description: MultiTenancyDiagnosticsConstants.ResolutionDurationDescription);
    }

    public static void RecordResolutionSuccess(string resolverType, string tenantId)
    {
        VKGuard.NotNullOrWhiteSpace(resolverType);
        VKGuard.NotNullOrWhiteSpace(tenantId);

        _resolutionSuccessCounter.Add(1,
            new TagList
            {
                { MultiTenancyDiagnosticsConstants.TagResolverType, resolverType },
                { MultiTenancyDiagnosticsConstants.TagTenantId, tenantId }
            });
    }

    public static void RecordResolutionFailure(string? resolverType, string errorType, string errorCode)
    {
        VKGuard.NotNullOrWhiteSpace(errorType);
        VKGuard.NotNullOrWhiteSpace(errorCode);

        _resolutionFailureCounter.Add(1,
            new TagList
            {
                { MultiTenancyDiagnosticsConstants.TagResolverType, resolverType ?? MultiTenancyDiagnosticsConstants.TagValueNone },
                { MultiTenancyDiagnosticsConstants.TagErrorType, errorType },
                { MultiTenancyDiagnosticsConstants.TagErrorCode, errorCode }
            });
    }

    public static void RecordResolutionDuration(double durationMs)
    {
        _resolutionDurationRecorder.Record(durationMs);
    }

    // --- Merged from MultiTenancyLog ---
    [LoggerMessage(
        Level = LogLevel.Debug,
        Message = "MultiTenancy middleware executing for request {TraceId}.")]
    public static partial void LogMiddlewareExecuting(this ILogger logger, string traceId);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Successfully resolved tenant '{TenantId}'. TraceId: {TraceId}")]
    public static partial void LogTenantResolved(this ILogger logger, string tenantId, string traceId);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Resolved tenant ID '{TenantId}' is invalid or too long. TraceId: {TraceId}")]
    public static partial void LogInvalidTenantId(this ILogger logger, string tenantId, string traceId);

    [LoggerMessage(
        Level = LogLevel.Debug,
        Message = "Tenant resolution failed: {ErrorDescription}. TraceId: {TraceId}")]
    public static partial void LogTenantResolutionFailed(this ILogger logger, string errorDescription, string traceId);

    [LoggerMessage(
        Level = LogLevel.Debug,
        Message = "Tenant resolved by {ResolverType} with TenantId {TenantId}")]
    public static partial void LogResolverSuccess(this ILogger logger, string resolverType, string tenantId);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Tenant '{TenantId}' resolved from HTTP Header '{HeaderName}'.")]
    public static partial void LogTenantResolvedFromHeader(this ILogger logger, string tenantId, string headerName);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Tenant '{TenantId}' resolved from URL Path '{RouteKey}'.")]
    public static partial void LogTenantResolvedFromPath(this ILogger logger, string tenantId, string routeKey);

    [LoggerMessage(
        Level = LogLevel.Trace,
        Message = "Resolver {ResolverType} did not resolve tenant: {ErrorDescription}")]
    public static partial void LogResolverSkip(this ILogger logger, string resolverType, string errorDescription);

    [LoggerMessage(
        Level = LogLevel.Debug,
        Message = "No resolver was able to resolve the tenant for the current request. TraceId: {TraceId}")]
    public static partial void LogNoResolverSuccess(this ILogger logger, string traceId);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Error occurred during tenant resolution in {ResolverType}")]
    public static partial void LogResolverError(this ILogger logger, Exception exception, string resolverType);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Anonymous tenant impersonation attempt blocked for request {TraceId}.")]
    public static partial void LogAnonymousImpersonationBlocked(this ILogger logger, string traceId);

    [LoggerMessage(
        Level = LogLevel.Critical,
        Message = "Unauthorized tenant impersonation attempt by user {User} blocked for request {TraceId}.")]
    public static partial void LogUnauthorizedImpersonationBlocked(this ILogger logger, string user, string traceId);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Administrative tenant impersonation granted for user {User} towards request {TraceId}.")]
    public static partial void LogAdministrativeImpersonationGranted(this ILogger logger, string user, string traceId);
}
