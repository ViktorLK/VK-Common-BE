using System.Collections.Generic;
using VK.Blocks.Core;

namespace VK.Blocks.Authentication.Jwt.Internal;

/// <summary>
/// Publishes JWT authentication schemes for semantic group policies.
/// </summary>
internal sealed class JwtSemanticSchemeProvider(VKJwtOptions options) : IVKSemanticSchemeProvider
{
    public IEnumerable<string> GetUserSchemes()
    {
        if (options.IsFeatureActivated())
        {
            yield return options.SchemeName;
        }
    }

    public IEnumerable<string> GetServiceSchemes()
    {
        if (options.IsFeatureActivated())
        {
            yield return options.SchemeName;
        }
    }

    public IEnumerable<string> GetInternalSchemes() => [];

    public IEnumerable<string> GetSchemesForPolicy(string policyName)
    {
        if (policyName == VKAuthPolicies.Jwt && options.IsFeatureActivated())
        {
            yield return options.SchemeName;
        }
    }
}
