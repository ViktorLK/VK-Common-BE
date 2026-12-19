using System.Collections.Generic;
using VK.Blocks.Core;

namespace VK.Blocks.Authentication.ApiKeys.Internal;

/// <summary>
/// Publishes API key authentication schemes for semantic group policies.
/// </summary>
internal sealed class ApiKeySemanticSchemeProvider(VKApiKeyOptions options) : IVKSemanticSchemeProvider
{
    public IEnumerable<string> GetUserSchemes() => [];

    public IEnumerable<string> GetServiceSchemes()
    {
        if (options.Enabled)
        {
            yield return options.SchemeName;
        }
    }

    public IEnumerable<string> GetInternalSchemes()
    {
        if (options.Enabled)
        {
            yield return options.SchemeName;
        }
    }

    public IEnumerable<string> GetSchemesForPolicy(string policyName)
    {
        if (policyName == VKAuthPolicies.ApiKey && options.Enabled)
        {
            yield return options.SchemeName;
        }
    }
}
