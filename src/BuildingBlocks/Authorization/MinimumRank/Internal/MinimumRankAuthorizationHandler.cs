using VK.Blocks.Authorization.Common.Diagnostics.Internal;
using System;
using System.Diagnostics;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using VK.Blocks.Authorization.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.MinimumRank.Internal;

/// <summary>
/// Handles <see cref="VKMinimumRankRequirement"/> by evaluating the user's rank.
/// Also provides programmatic evaluation via <see cref="IVKMinimumRankEvaluator"/>.
/// </summary>
internal sealed class MinimumRankAuthorizationHandler(
    IVKRankProvider rankProvider,
    VKAuthorizationOptions globalOptions,
    ILogger<MinimumRankAuthorizationHandler> logger,
    IVKAuthorizationAuditHook? auditHook = null)
    : AuthorizationHandler<VKMinimumRankRequirement>, IVKMinimumRankEvaluator
{
    private static string PolicyName => MinimumRankConstants.FeatureName;

    private readonly IVKRankProvider _rankProvider = VKGuard.NotNull(rankProvider);
    private readonly VKAuthorizationOptions _globalOptions = VKGuard.NotNull(globalOptions);
    private readonly ILogger<MinimumRankAuthorizationHandler> _logger = VKGuard.NotNull(logger);

    /// <inheritdoc />
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        VKMinimumRankRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var result = await HasMinimumRankAsync(
                context.User,
                new VKMinimumRankArgs { MinimumRank = requirement.MinimumRankValue, EnumType = requirement.EnumType })
            .ConfigureAwait(false);

        if (!result.IsSuccess || !result.Value)
        {
            if (_globalOptions.ShouldFailOpen(PolicyName, _logger))
            {
                result = VKResult.Success(true);
            }
        }

        if (auditHook is not null)
        {
            await auditHook.AuditDecisionAsync(PolicyName, context.User, result, default).ConfigureAwait(false);
        }

        context.ApplyResult(requirement, result, this);
    }

    /// <inheritdoc />
    public async ValueTask<VKResult<bool>> HasMinimumRankAsync(
        ClaimsPrincipal user,
        VKMinimumRankArgs? args = null,
        CancellationToken ct = default)
    {
        VKGuard.NotNull(user);
        var userId = user.Identity?.Name ?? VKBlocksConstants.UnknownIdentity;

        // 0. Merge settings (AP.05)
        var minimumRank = args.MergeWith(VKMinimumRankArgs.Empty).MinimumRank.MergeWith(0);
        var enumType = args.MergeWith(VKMinimumRankArgs.Empty).EnumType;
        var rankClaimType = args?.RankClaimType;

        // 1. SuperAdmin Bypass Logic (Centralized via extension)
        if (user.IsSuperAdmin(_globalOptions))
        {
            _logger.LogAuthorizationSucceeded(userId, 99999, minimumRank);
            return VKResult.Success(true);
        }


        var sw = Stopwatch.StartNew();

        // 2. Resolve rank via local override or rank provider
        string? rankValueStr;
        if (rankClaimType is not null)
        {
            rankValueStr = user.FindFirstValue(rankClaimType);
        }
        else
        {
            rankValueStr = await _rankProvider.GetRankAsync(user, ct).ConfigureAwait(false);
        }

        if (string.IsNullOrEmpty(rankValueStr))
        {
            sw.RecordEvaluation(PolicyName, VKResult.Success(false));
            _logger.LogMissingRankClaim(userId);
            return VKResult.Success(false);
        }


        // 3. Parse rank
        int userRankValue;
        if (int.TryParse(rankValueStr, out var parsedInt))
        {
            userRankValue = parsedInt;
        }
        else if (enumType is not null && Enum.TryParse(enumType, rankValueStr, out var parsedEnum) && parsedEnum is not null)
        {
            userRankValue = (int)parsedEnum;
        }
        else
        {
            sw.RecordEvaluation(PolicyName, VKResult.Success(false));
            _logger.LogMissingRankClaim(userId);
            return VKResult.Success(false);
        }


        // 4. Compare and Record
        var isAllowed = userRankValue >= minimumRank;
        sw.RecordEvaluation(PolicyName, VKResult.Success(isAllowed));

        if (isAllowed)
        {
            _logger.LogAuthorizationSucceeded(userId, userRankValue, minimumRank);
            return VKResult.Success(true);
        }

        _logger.LogAuthorizationFailed(userId, userRankValue, minimumRank);
        return VKResult.Success(false);
    }
}
