using System.Collections.Generic;
using FluentAssertions;
using VK.Blocks.Authentication.OAuth.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.Authentication.UnitTests.OAuth.Internal;

public sealed class OAuthSemanticSchemeProviderTests
{
    [Fact]
    public void GetUserSchemes_ShouldReturnEmpty_WhenDisabled()
    {
        var provider = new OAuthSemanticSchemeProvider(new VKOAuthOptions { Enabled = false });
        var result = provider.GetUserSchemes();
        result.Should().BeEmpty();
    }

    [Fact]
    public void GetUserSchemes_ShouldReturnProviderSchemes_WhenEnabled()
    {
        var options = new VKOAuthOptions
        {
            Enabled = true,
            Providers = new Dictionary<string, VKOAuthProviderOptions>
            {
                ["GitHub"] = new()
                {
                    Enabled = true,
                    SchemeName = "GitHub-Auth",
                    ClientId = "id",
                    ClientSecret = "sec",
                    Authority = "auth",
                    CallbackPath = "/cb"
                },
                ["Google"] = new()
                {
                    Enabled = true,
                    ClientId = "id",
                    ClientSecret = "sec",
                    Authority = "auth",
                    CallbackPath = "/cb"
                },
                ["Facebook"] = new()
                {
                    Enabled = false,
                    ClientId = "id",
                    ClientSecret = "sec",
                    Authority = "auth",
                    CallbackPath = "/cb"
                }
            }
        };
        var provider = new OAuthSemanticSchemeProvider(options);
        var result = provider.GetUserSchemes();
        result.Should().HaveCount(2).And.Contain(["GitHub-Auth", "Google"]);
    }

    [Fact]
    public void GetSchemesForPolicy_ShouldReturnEmpty_ForUnknownPolicy()
    {
        var provider = new OAuthSemanticSchemeProvider(new VKOAuthOptions());
        var result = provider.GetSchemesForPolicy("SomeOtherPolicy");
        result.Should().BeEmpty();
    }

    [Fact]
    public void GetSchemesForPolicy_ShouldReturnSchemes_ForOAuthPolicy()
    {
        var options = new VKOAuthOptions
        {
            Enabled = true,
            Providers = new Dictionary<string, VKOAuthProviderOptions>
            {
                ["GitHub"] = new() { Enabled = true, ClientId = "id", ClientSecret = "sec", Authority = "auth", CallbackPath = "/cb" }
            }
        };
        var provider = new OAuthSemanticSchemeProvider(options);
        var result = provider.GetSchemesForPolicy(VKAuthPolicies.OAuth);
        result.Should().HaveCount(1).And.Contain("GitHub");
    }
}
