using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using VK.Blocks.AI;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Security.Internal;

namespace VK.Blocks.AI.Synapse.UnitTests.Security;

public sealed class ConfigurationAICredentialResolverTests
{
    private static ConfigurationAICredentialResolver CreateResolver(
        Dictionary<string, string?> configValues,
        List<string>? allowedRefs = null,
        string prefix = "platform:")
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(configValues)
            .Build();
        var options = new VKSecurityOptions
        {
            PlatformCredentialPrefix = prefix,
            AllowedPlatformCredentialRefs = allowedRefs ?? new List<string>()
        };
        return new ConfigurationAICredentialResolver(config, options);
    }

    [Fact]
    public async Task ResolveAsync_WhenAllowlistedAndConfigured_ReturnsSensitiveString()
    {
        var resolver = CreateResolver(
            new Dictionary<string, string?> { ["AI:Credentials:OpenAI:Primary"] = "sk-secret-123" },
            new List<string> { " platform:OpenAI:Primary " });

        var result = await resolver.ResolveAsync(new VKAIScopeKey("t1"), "platform:OpenAI:Primary");

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new VK.Blocks.Core.VKSensitiveString("sk-secret-123"));
    }

    [Fact]
    public async Task ResolveAsync_WhenRefContainsCredentialsPrefix_NormalizesSubKey()
    {
        var resolver = CreateResolver(
            new Dictionary<string, string?> { ["AI:Credentials:Anthropic"] = "sk-ant-999" },
            new List<string> { "platform:AI:Credentials:Anthropic" });

        var result = await resolver.ResolveAsync(new VKAIScopeKey("t1"), "platform:AI:Credentials:Anthropic");

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new VK.Blocks.Core.VKSensitiveString("sk-ant-999"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("other:OpenAI")]
    [InlineData("platform:NotAllowlisted")]
    [InlineData("platform:")]
    [InlineData("platform:..:secret")]
    [InlineData("platform::leading")]
    [InlineData("platform:trailing:")]
    [InlineData("platform:double::colon")]
    [InlineData("platform:AI:Credentials:")]
    public async Task ResolveAsync_WhenInvalidOrUnauthorized_ReturnsUnauthorizedConnection(string credentialRef)
    {
        var resolver = CreateResolver(
            new Dictionary<string, string?> { ["AI:Credentials:OpenAI"] = "sk-1" },
            new List<string>
            {
                "platform:",
                "platform:..:secret",
                "platform::leading",
                "platform:trailing:",
                "platform:double::colon",
                "platform:AI:Credentials:"
            });

        var result = await resolver.ResolveAsync(new VKAIScopeKey("t1"), credentialRef);

        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKAISynapseErrors.UnauthorizedConnection.Code);
    }

    [Fact]
    public async Task ResolveAsync_WhenSecretMissingInConfiguration_ReturnsPlatformServiceUnavailable()
    {
        var resolver = CreateResolver(
            new Dictionary<string, string?>(),
            new List<string> { "platform:MissingKey" });

        var result = await resolver.ResolveAsync(new VKAIScopeKey("t1"), "platform:MissingKey");

        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKAISynapseErrors.PlatformServiceUnavailable.Code);
    }

    [Fact]
    public async Task ResolveAsync_WhenCancelled_ThrowsOperationCanceledException()
    {
        var resolver = CreateResolver(new Dictionary<string, string?>());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await FluentActions.Invoking(() => resolver.ResolveAsync(new VKAIScopeKey("t1"), "platform:k", cts.Token).AsTask())
            .Should().ThrowAsync<OperationCanceledException>();
    }
}
