using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using VK.Blocks.Authorization;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy.Authorization.Diagnostics.Internal;

namespace VK.Blocks.MultiTenancy.Authorization.Entitlements;

/// <summary>
/// Bridge implementation of <see cref="AuthorizationHandler{TRequirement}"/> for <see cref="VKTenantFeatureRequirement"/>.
/// This class lives in the integration module to maintain physical separation between MultiTenancy and Authorization core blocks.
/// </summary>
internal sealed class TenantFeatureAuthorizationHandler(
    IVKTenantFeatureEvaluator featureEvaluator,
    IVKTenantContext tenantContext,
    ILogger<TenantFeatureAuthorizationHandler> logger)
    : AuthorizationHandler<VKTenantFeatureRequirement>
{
    private const string PolicyName = "TenantFeature";
    private readonly IVKTenantFeatureEvaluator _featureEvaluator = featureEvaluator;
    private readonly IVKTenantContext _tenantContext = tenantContext;
    private readonly ILogger<TenantFeatureAuthorizationHandler> _logger = logger;

    /// <inheritdoc />
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        VKTenantFeatureRequirement requirement)
    {
        var sw = Stopwatch.StartNew();
        var tenantId = _tenantContext.TenantId;

        // Evaluate the feature against the current tenant's metadata
        var result = await _featureEvaluator.IsFeatureEnabledAsync(requirement.FeatureName).ConfigureAwait(false);

        // Record metrics and tracing
        sw.RecordEvaluation(PolicyName, result);
        MultiTenancyAuthorizationDiagnostics.RecordFeatureCheck(
            result.IsSuccess && result.Value ? "Success" : "Failure",
            requirement.FeatureName,
            tenantId.ToString());

        if (result.IsSuccess && result.Value)
        {
            _logger.LogFeatureAuthorization("SUCCESS", requirement.FeatureName, tenantId.ToString());
            context.Succeed(requirement);
        }
        else
        {
            var reason = result.IsFailure ? result.FirstError.Description : "Feature disabled";
            _logger.LogFeatureAuthorizationFailed(requirement.FeatureName, reason, tenantId.ToString());

            // Fails authorization
            context.Fail();
        }
    }
}
