using System.Security.Claims;


namespace VK.Blocks.Authorization.TenantIsolation.Internal;

/// <summary>
/// Default implementation of <see cref="IVKUserTenantProvider"/> that retrieves tenant ID from claims.
/// </summary>
internal sealed class DefaultUserTenantProvider(
    VKTenantIsolationOptions options,
    VKAuthorizationOptions globalOptions) : IVKUserTenantProvider
{
    private readonly VKTenantIsolationOptions _options = options;
    private readonly VKAuthorizationOptions _globalOptions = globalOptions;

    /// <inheritdoc />
    public string? GetUserTenantId(ClaimsPrincipal user)
    {
        var claimType = _options.TenantClaimType ?? _globalOptions.TenantClaimType;
        return user.FindFirstValue(claimType);
    }
}
