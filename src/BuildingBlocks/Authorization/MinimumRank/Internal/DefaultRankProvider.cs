using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;


namespace VK.Blocks.Authorization.MinimumRank.Internal;

/// <inheritdoc />
internal sealed class DefaultRankProvider(
    VKMinimumRankOptions options,
    VKAuthorizationOptions globalOptions) : IVKRankProvider
{
    private readonly VKMinimumRankOptions _options = options;
    private readonly VKAuthorizationOptions _globalOptions = globalOptions;

    /// <inheritdoc />
    public ValueTask<string?> GetRankAsync(ClaimsPrincipal user, CancellationToken ct = default)
    {
        var claimType = _options.RankClaimType ?? _globalOptions.RankClaimType;
        return ValueTask.FromResult(user.FindFirstValue(claimType));
    }
}
