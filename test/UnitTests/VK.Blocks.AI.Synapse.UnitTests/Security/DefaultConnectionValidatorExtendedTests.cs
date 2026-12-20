using System.Collections.Generic;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Security.Internal;
using VK.Blocks.AI.Synapse.UnitTests.Builders;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.UnitTests.Security;

public sealed class DefaultConnectionValidatorExtendedTests
{
    [Theory]
    [InlineData("https://localhost/v1")]
    [InlineData("https://sub.localhost/v1")]
    [InlineData("https://service.local/v1")]
    [InlineData("https://api.internal/v1")]
    [InlineData("https://127.0.0.1/v1")]
    [InlineData("https://0.0.0.0/v1")]
    [InlineData("https://10.0.0.1/v1")]
    [InlineData("https://100.64.0.1/v1")]
    [InlineData("https://169.254.169.254/latest")]
    [InlineData("https://172.16.0.1/v1")]
    [InlineData("https://192.168.1.10/v1")]
    [InlineData("https://224.0.0.1/v1")]
    [InlineData("https://[::1]/v1")]
    [InlineData("https://[fe80::1]/v1")]
    [InlineData("https://[fc00::1]/v1")]
    [InlineData("https://[ff02::1]/v1")]
    [InlineData("https://[::ffff:10.0.0.1]/v1")]
    public void ValidateEndpoint_BlocksRestrictedHostsUnlessAllowlisted(string endpoint)
    {
        var strict = new DefaultConnectionValidator(new VKSecurityOptions());
        strict.ValidateEndpoint(endpoint).FirstError.Code.Should().Be(VKAISynapseErrors.UnauthorizedConnection.Code);

        var allowlisted = new DefaultConnectionValidator(new VKSecurityOptions
        {
            AllowedEndpoints = [endpoint]
        });
        allowlisted.ValidateEndpoint(endpoint).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void ValidateEndpoint_AllowsPublicIpAndRejectsNonHttps()
    {
        var validator = new DefaultConnectionValidator(new VKSecurityOptions());

        validator.ValidateEndpoint("https://8.8.8.8/v1").IsSuccess.Should().BeTrue();
        validator.ValidateEndpoint("https://[2001:4860:4860::8888]/v1").IsSuccess.Should().BeTrue();
        validator.ValidateEndpoint("http://api.openai.com/v1").FirstError.Code.Should().Be(VKAISynapseErrors.InvalidEndpoint.Code);
        validator.ValidateEndpoint("not-a-uri").FirstError.Code.Should().Be(VKAISynapseErrors.InvalidEndpoint.Code);
    }

    [Fact]
    public void ValidateApiKey_EnforcesByokAllowlistWhenConfigured()
    {
        var validator = new DefaultConnectionValidator(new VKSecurityOptions
        {
            AllowedByokKeys = ["sk-allowed"]
        });

        validator.ValidateApiKey(null).IsSuccess.Should().BeTrue();
        validator.ValidateApiKey(new VKSensitiveString("")).IsSuccess.Should().BeTrue();
        validator.ValidateApiKey(new VKSensitiveString("sk-allowed")).IsSuccess.Should().BeTrue();
        validator.ValidateApiKey(new VKSensitiveString("sk-denied")).FirstError.Code.Should().Be(VKAISynapseErrors.UnauthorizedConnection.Code);
    }

    [Fact]
    public void ValidateConnectionOriginAndCredential_EnforcesTenantAndPlatformPolicies()
    {
        var validator = new DefaultConnectionValidator(new VKSecurityOptions
        {
            PlatformCredentialPrefix = "platform:",
            AllowedPlatformCredentialRefs = ["platform:openai-prod"]
        });

        // Tenant using platform prefix -> rejected
        var tenantSpoof = new VKAIConnectionBuilder().Build() with
        {
            Origin = VKAIConnectionOrigin.Tenant,
            CredentialRef = "platform:openai-prod"
        };
        validator.ValidateConnection(tenantSpoof).FirstError.Code.Should().Be(VKAISynapseErrors.UnauthorizedConnection.Code);

        // Tenant using own ref -> allowed
        var tenantOk = tenantSpoof with { CredentialRef = "tenant:my-key" };
        validator.ValidateConnection(tenantOk).IsSuccess.Should().BeTrue();

        // Platform without allowlisted ref -> rejected
        var platformBadRef = new VKAIConnectionBuilder().Build() with
        {
            Origin = VKAIConnectionOrigin.Platform,
            CredentialRef = "platform:unknown",
            QuotaPolicyName = "standard"
        };
        validator.ValidateConnection(platformBadRef).FirstError.Code.Should().Be(VKAISynapseErrors.UnauthorizedConnection.Code);

        // Platform without quota policy -> PlatformQuotaPolicyRequired
        var platformNoQuota = platformBadRef with
        {
            CredentialRef = "platform:openai-prod",
            QuotaPolicyName = null
        };
        validator.ValidateConnection(platformNoQuota).FirstError.Code.Should().Be(VKAISynapseErrors.PlatformQuotaPolicyRequired.Code);

        // Platform with allowlisted ref + quota policy -> allowed
        var platformOk = platformNoQuota with { QuotaPolicyName = "standard" };
        validator.ValidateConnection(platformOk).IsSuccess.Should().BeTrue();
    }
}
