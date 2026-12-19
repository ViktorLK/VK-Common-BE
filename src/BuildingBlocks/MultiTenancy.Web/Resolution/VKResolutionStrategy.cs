namespace VK.Blocks.MultiTenancy.Web;

/// <summary>
/// Defines the available strategies for tenant resolution in a web context.
/// </summary>
public enum VKResolutionStrategy : byte
{
    /// <summary>
    /// Resolve tenant from a specific HTTP header.
    /// </summary>
    Header = 0,

    /// <summary>
    /// Resolve tenant from route data (e.g. {tenant}/api/...).
    /// </summary>
    Path = 1,

    /// <summary>
    /// Resolve tenant from the request host (e.g. tenant1.example.com).
    /// </summary>
    Domain = 2,

    /// <summary>
    /// Resolve tenant from the authenticated user's claims.
    /// </summary>
    Claim = 3,

    /// <summary>
    /// Resolve tenant from a query string parameter.
    /// </summary>
    QueryString = 4
}
