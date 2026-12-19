using System.Net;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Authorization.Generated;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.Common.Diagnostics.Internal;

/// <summary>
/// Provides centralized diagnostics and telemetry for the Authorization block.
/// The Source Generator automatically emits the ActivitySource and Meter fields for this class.
/// </summary>
[ExcludeFromCodeCoverage]
[VKBlockDiagnostics<VKAuthorizationBlock>]
internal static partial class AuthorizationDiagnostics
{
    private static readonly Counter<long> _authorizationDecisions;

    private static readonly Counter<long> _failureReasons;

    private static readonly Histogram<double> _evaluationDuration;

    /// <summary>
    /// Initializes static members of the <see cref="AuthorizationDiagnostics"/> class.
    /// </summary>
    static AuthorizationDiagnostics()
    {
        _authorizationDecisions = Meter.CreateCounter<long>(
            VKAuthorizationDiagnosticsConstants.DecisionCounterName,
            description: VKAuthorizationDiagnosticsConstants.DecisionCounterDescription);

        _failureReasons = Meter.CreateCounter<long>(
            VKAuthorizationDiagnosticsConstants.FailureReasonsCounterName,
            description: VKAuthorizationDiagnosticsConstants.FailureReasonsCounterDescription);

        _evaluationDuration = Meter.CreateHistogram<double>(
            VKAuthorizationDiagnosticsConstants.EvaluationDurationName,
            unit: VKAuthorizationDiagnosticsConstants.EvaluationDurationUnit,
            description: VKAuthorizationDiagnosticsConstants.EvaluationDurationDescription);
    }

    /// <summary>
    /// Gets the compile-time authorization metadata (topology).
    /// </summary>
    /// <returns>A map of endpoint names to authorization information.</returns>
    public static IReadOnlyDictionary<string, VKEndpointAuthorizationInfo> GetAuthorizationMetadata()
        => AuthorizationMetadata.Endpoints;

    /// <summary>
    /// Gets the deterministic hash of the authorization metadata.
    /// </summary>
    /// <returns>A deterministic hash string representating the metadata state.</returns>
    public static string GetMetadataHash() => AuthorizationMetadata.MetadataHash;

    /// <summary>
    /// Gets runtime information about all registered authorization handlers and VKPermission evaluators.
    /// </summary>
    /// <param name="serviceProvider">The service provider to resolve handler information.</param>
    /// <returns>A collection of registered authorization handlers.</returns>
    public static Task<IEnumerable<VKAuthorizationHandlerInfo>> GetRegisteredHandlersAsync(IServiceProvider serviceProvider)
    {
        var handlers = serviceProvider.GetServices<IAuthorizationHandler>();
        var evaluators = serviceProvider.GetServices<IVKPermissionEvaluator>();

        var result = new List<VKAuthorizationHandlerInfo>();

        foreach (var handler in handlers)
        {
            result.Add(new VKAuthorizationHandlerInfo
            {
                HandlerType = handler.GetType().Name,
                IsPermissionEvaluator = handler is IVKPermissionEvaluator,
                DisplayName = handler.GetType().Name.Replace("Handler", "")
            });
        }

        // Add evaluators that might not be registered as IAuthorizationHandler (rare but possible)
        foreach (var evaluator in evaluators)
        {
            if (result.All(r => r.HandlerType != evaluator.GetType().Name))
            {
                result.Add(new VKAuthorizationHandlerInfo
                {
                    HandlerType = evaluator.GetType().Name,
                    IsPermissionEvaluator = true,
                    DisplayName = evaluator.GetType().Name.Replace("Evaluator", "")
                });
            }
        }

        return Task.FromResult<IEnumerable<VKAuthorizationHandlerInfo>>(result);
    }

    /// <summary>
    /// Records an authorization decision.
    /// </summary>
    /// <param name="policyName">The name of the policy being evaluated.</param>
    /// <param name="isAllowed">Whether the authorization was successful.</param>
    internal static void RecordDecision(string policyName, bool isAllowed)
    {
        _authorizationDecisions.Add(1,
            new KeyValuePair<string, object?>(VKAuthorizationDiagnosticsConstants.TagPolicyName, policyName),
            new KeyValuePair<string, object?>(VKAuthorizationDiagnosticsConstants.TagDecision, isAllowed ? "Allowed" : "Denied"));
    }

    /// <summary>
    /// Records the specific error code for an authorization failure.
    /// </summary>
    /// <param name="policyName">The name of the policy that failed.</param>
    /// <param name="error">The <see cref="VKError"/> representing the failure.</param>
    internal static void RecordFailure(string policyName, VKError error)
    {
        _failureReasons.Add(1,
            new KeyValuePair<string, object?>(VKAuthorizationDiagnosticsConstants.TagPolicyName, policyName),
            new KeyValuePair<string, object?>(VKAuthorizationDiagnosticsConstants.TagErrorCode, error.Code));
    }

    /// <summary>
    /// Records the duration of an authorization evaluation.
    /// </summary>
    /// <param name="policyName">The name of the policy being evaluated.</param>
    /// <param name="durationMs">The duration in milliseconds.</param>
    /// <param name="isAllowed">Whether the authorization was successful.</param>
    internal static void RecordEvaluationDuration(string policyName, double durationMs, bool isAllowed)
    {
        _evaluationDuration.Record(durationMs,
            new KeyValuePair<string, object?>(VKAuthorizationDiagnosticsConstants.TagPolicyName, policyName),
            new KeyValuePair<string, object?>(VKAuthorizationDiagnosticsConstants.TagDecision, isAllowed ? "Allowed" : "Denied"));
    }

    // --- Merged from DynamicPoliciesLog ---
    [LoggerMessage(
        Level = LogLevel.Information,
        EventId = 101,
        Message = "Dynamic authorization succeeded for user {UserId} on requirement {RequirementName}. Operator: {Operator}.")]
    internal static partial void LogDynamicAuthorizationSucceeded(
        this ILogger logger,
        string userId,
        string requirementName,
        string @operator);

    [LoggerMessage(
        Level = LogLevel.Warning,
        EventId = 102,
        Message = "Dynamic authorization failed for user {UserId} on requirement {RequirementName}. Operator: {Operator}. Reason: {Reason}")]
    internal static partial void LogDynamicAuthorizationFailed(
        this ILogger logger,
        string userId,
        string requirementName,
        string @operator,
        string reason);

    [LoggerMessage(
        Level = LogLevel.Error,
        EventId = 103,
        Message = "VKError occurred during dynamic authorization check for user {UserId} on requirement {RequirementName}. Code: {ErrorCode}. Message: {ErrorMessage}")]
    internal static partial void LogDynamicAuthorizationError(
        this ILogger logger,
        string userId,
        string requirementName,
        string errorCode,
        string errorMessage);

    // --- Merged from InternalNetworkLog ---
    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Internal network check succeeded for user {UserId}. Source IP: {RemoteIp}. Policy: {PolicyName}.")]
    internal static partial void LogInternalNetworkGranted(
        this ILogger logger,
        string userId,
        IPAddress? remoteIp,
        string policyName);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Internal network check denied for user {UserId}. IP {RemoteIp} is not in an allowed range. Policy: {PolicyName}.")]
    internal static partial void LogInternalNetworkDenied(
        this ILogger logger,
        string userId,
        IPAddress? remoteIp,
        string policyName);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Internal network check failed for user {UserId}. Remote IP address could not be determined. Policy: {PolicyName}.")]
    internal static partial void LogRemoteIpCouldNotBeDetermined(
        this ILogger logger,
        string userId,
        string policyName);

    // --- Merged from MinimumRankLog ---
    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Minimum rank authorization succeeded for user {UserId}. User rank {UserRank} satisfies minimum {MinimumRank}.")]
    internal static partial void LogAuthorizationSucceeded(
        this ILogger logger,
        string userId,
        int userRank,
        int minimumRank);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Minimum rank authorization failed for user {UserId}. User rank {UserRank} is below minimum {MinimumRank}.")]
    internal static partial void LogAuthorizationFailed(
        this ILogger logger,
        string userId,
        int userRank,
        int minimumRank);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Minimum rank authorization failed for user {UserId}. Missing or invalid rank claim.")]
    internal static partial void LogMissingRankClaim(
        this ILogger logger,
        string userId);

    // --- Merged from PermissionsLog ---
    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Permission '{permission}' granted to user {userId}.")]
    internal static partial void LogPermissionGranted(
        this ILogger logger,
        string permission,
        string userId);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Permission '{permission}' denied to user {userId}.")]
    internal static partial void LogPermissionDenied(
        this ILogger logger,
        string permission,
        string userId);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Error occurred while checking permission '{permission}' for user {userId}: {errorCode} - {errorMessage}")]
    internal static partial void LogPermissionCheckError(
        this ILogger logger,
        string permission,
        string userId,
        string errorCode,
        string errorMessage);

    // --- Merged from RolesLog ---
    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Role '{Role}' granted to user {UserId}.")]
    internal static partial void LogRoleGranted(
        this ILogger logger,
        string role,
        string userId);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Access denied. User {UserId} is missing the required roles: {RequiredRoles}.")]
    internal static partial void LogRolesDenied(
        this ILogger logger,
        string userId,
        string requiredRoles);

    // --- Merged from TenantIsolationLog ---
    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Tenant isolation check succeeded for user {UserId}. User Tenant: {UserTenantId}. Target Tenant: {TargetTenantId}. Policy: {PolicyName}.")]
    internal static partial void LogTenantCheckSucceeded(
        this ILogger logger,
        string userId,
        string? userTenantId,
        string? targetTenantId,
        string policyName);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Tenant isolation mismatch for user {UserId}. User Tenant: {UserTenantId}. Target Tenant: {TargetTenantId}. Policy: {PolicyName}.")]
    internal static partial void LogTenantCheckMismatch(
        this ILogger logger,
        string userId,
        string? userTenantId,
        string? targetTenantId,
        string policyName);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Tenant isolation check failed for user {UserId}. Missing User Tenant ID. Policy: {PolicyName}.")]
    internal static partial void LogTenantCheckMissingId(
        this ILogger logger,
        string userId,
        string policyName);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "VKError occurred during tenant isolation check for user {UserId}. Policy: {PolicyName}. VKError: {ErrorCode} - {ErrorMessage}")]
    internal static partial void LogTenantCheckError(
        this ILogger logger,
        string userId,
        string policyName,
        string errorCode,
        string errorMessage);

    // --- Merged from WorkingHoursLog ---
    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Working hours authorization succeeded for user {UserId}. Current time {Now} is within window {Start}-{End}. Policy: {PolicyName}.")]
    internal static partial void LogAuthorizationSucceeded(
        this ILogger logger,
        string userId,
        TimeOnly now,
        TimeOnly start,
        TimeOnly end,
        string policyName);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Working hours authorization failed for user {UserId}. Current time {Now} is outside window {Start}-{End}. Policy: {PolicyName}.")]
    internal static partial void LogAuthorizationFailed(
        this ILogger logger,
        string userId,
        TimeOnly now,
        TimeOnly start,
        TimeOnly end,
        string policyName);
}
