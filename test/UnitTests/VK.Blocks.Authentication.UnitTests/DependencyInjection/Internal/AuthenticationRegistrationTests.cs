using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VK.Blocks.Authentication.Common.Internal;
using VK.Blocks.Authentication.Common.DependencyInjection.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.Authentication.UnitTests.DependencyInjection.Internal;

public sealed class AuthenticationRegistrationTests
{
    private readonly ServiceCollection _services;
    private readonly IConfiguration _configuration;

    public AuthenticationRegistrationTests()
    {
        _services = new ServiceCollection();
        _services.AddLogging();

        var configData = new Dictionary<string, string?>
        {
            ["VKBlocks:Authentication:Enabled"] = "true",
            ["VKBlocks:Authentication:DefaultScheme"] = "Bearer",
            ["VKBlocks:Authentication:Jwt:Enabled"] = "true",
            ["VKBlocks:Authentication:Jwt:SecretKey"] = "SuperSecretKeyThatIsLongEnoughToPassValidation",
            ["VKBlocks:Authentication:Jwt:Issuer"] = "TestIssuer",
            ["VKBlocks:Authentication:Jwt:Audience"] = "TestAudience"
        };

        _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configData)
            .Build();
    }

    [Fact]
    public void AddAuthenticationBlock_WhenCoreNotRegistered_ShouldThrow()
    {
        // Act
        var action = () => _services.AddVKAuthenticationBlock(_configuration);

        // Assert
        action.Should().Throw<VKDependencyException>();
    }

    [Fact]
    public void AddAuthenticationBlock_WhenMissingSection_ShouldRegisterWithDefaultOptions()
    {
        // Arrange
        _services.RegisterCoreBlock();
        var config = new ConfigurationBuilder().Build();

        // Act
        _services.AddVKAuthenticationBlock(config);
        using var serviceProvider = _services.BuildServiceProvider();

        // Assert
        serviceProvider.GetService<IClaimsTransformation>().Should().NotBeNull().And.BeOfType<ClaimsTransformer>();
        var options = serviceProvider.GetService<IOptions<VKAuthenticationOptions>>()?.Value;
        options.Should().NotBeNull();
        options.Should().BeEquivalentTo(new VKAuthenticationOptions());
    }

    [Fact]
    public void AddAuthenticationBlock_WhenRegistered_ShouldProvideServices()
    {
        // Arrange
        _services.RegisterCoreBlock();

        // Act
        _services.AddVKAuthenticationBlock(_configuration);

        // Assert
        using var serviceProvider = _services.BuildServiceProvider();

        serviceProvider.GetService<IClaimsTransformation>().Should().NotBeNull().And.BeOfType<ClaimsTransformer>();
        serviceProvider.GetService<IOptions<VKAuthenticationOptions>>().Should().NotBeNull();
        serviceProvider.GetServices<IValidateOptions<VKAuthenticationOptions>>().Should().Contain(v => v is VKAuthenticationBlock.OptionsValidator);
    }

    [Fact]
    public void AddAuthenticationBlock_WithFunc_ShouldConfigureOptions()
    {
        // Arrange
        _services.RegisterCoreBlock();

        // Act
        _services.AddVKAuthenticationBlock(_configuration, d => d with
        {
            DefaultScheme = "Custom",
            InMemoryCleanupIntervalMinutes = 20
        })
        .AddVKJwt(j => j with { Enabled = true, Issuer = "ActionIssuer" })
        .AddVKApiKey(a => a with { Enabled = true })
        .AddVKOAuth(o => o with 
        { 
            Enabled = true,
            Providers = new Dictionary<string, VKOAuthProviderOptions>
            {
                ["Google"] = new VKOAuthProviderOptions
                {
                    Enabled = true,
                    ClientId = "client-id",
                    ClientSecret = "client-secret",
                    Authority = "https://accounts.google.com",
                    CallbackPath = "/signin-google"
                }
            }
        });

        using var serviceProvider = _services.BuildServiceProvider();
        var options = serviceProvider.GetRequiredService<IOptions<VKAuthenticationOptions>>().Value;
        var defaultsOptions = serviceProvider.GetRequiredService<IOptions<VKAuthenticationOptions>>().Value;
        var jwtOptions = serviceProvider.GetRequiredService<IOptions<VKJwtOptions>>().Value;
        var apiKeyOptions = serviceProvider.GetRequiredService<IOptions<VKApiKeyOptions>>().Value;
        var oauthOptions = serviceProvider.GetRequiredService<IOptions<VKOAuthOptions>>().Value;

        // Assert
        defaultsOptions.DefaultScheme.Should().Be("Custom");
        defaultsOptions.InMemoryCleanupIntervalMinutes.Should().Be(20);
        jwtOptions.Enabled.Should().BeTrue();
        jwtOptions.Issuer.Should().Be("ActionIssuer");
        apiKeyOptions.Enabled.Should().BeTrue();
        oauthOptions.Enabled.Should().BeTrue();
    }

    [Fact]
    public void AddAuthenticationBlock_IsIdempotent()
    {
        // Arrange
        _services.RegisterCoreBlock();
        _services.AddVKAuthenticationBlock(_configuration);
        var countBefore = _services.Count;

        // Act
        _services.AddVKAuthenticationBlock(_configuration);

        // Assert
        _services.Count.Should().Be(countBefore);
    }

    [Fact]
    public void AddVKDefaultFeatures_RegistersAllFeatures()
    {
        // Arrange
        _services.RegisterCoreBlock();

        // Act
        _services.AddVKAuthenticationBlock(_configuration)
                 .AddVKAuthenticationDefaultFeatures();

        // Assert
        _services.IsVKBlockRegistered<JwtFeature>().Should().BeTrue();
        _services.IsVKBlockRegistered<ApiKeyFeature>().Should().BeTrue();
        _services.IsVKBlockRegistered<OAuthFeature>().Should().BeTrue();
    }

    [Fact]
    public void AddVKJwt_IsIdempotent_ViaMarker()
    {
        // Arrange
        _services.RegisterCoreBlock();
        var builder = _services.AddVKAuthenticationBlock(_configuration);
        builder.AddVKJwt();
        var countAfterFirst = _services.Count;

        // Act
        builder.AddVKJwt();

        // Assert
        _services.Count.Should().Be(countAfterFirst);
        _services.IsVKBlockRegistered<JwtFeature>().Should().BeTrue();
    }

    [Fact]
    public void AddAuthenticationBlock_WhenOnlyJwtEnabled_RegistersSemanticSchemeProviders()
    {
        // Arrange
        _services.RegisterCoreBlock();
        var jwtOnlyConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["VKBlocks:Authentication:Enabled"] = "true",
                ["VKBlocks:Authentication:DefaultScheme"] = "Bearer",
                ["VKBlocks:Authentication:Jwt:Enabled"] = "true",
                ["VKBlocks:Authentication:Jwt:Issuer"] = "test-issuer",
                ["VKBlocks:Authentication:Jwt:Audience"] = "test-audience",
                ["VKBlocks:Authentication:Jwt:SecretKey"] = "SuperSecretKeyThatIsLongEnoughToPassValidation",
                ["VKBlocks:Authentication:ApiKey:Enabled"] = "false"
            })
            .Build();

        // Act
        _services.AddVKAuthenticationBlock(jwtOnlyConfig).AddVKJwt();
        using var serviceProvider = _services.BuildServiceProvider();

        var providers = serviceProvider.GetServices<IVKSemanticSchemeProvider>().ToList();

        // Assert
        providers.Should().NotBeEmpty();
        var jwtProvider = providers.Should().ContainSingle(p => p.GetType().Name.Contains("Jwt")).Subject;
        jwtProvider.GetUserSchemes().Should().Contain("Bearer");
        jwtProvider.GetServiceSchemes().Should().Contain("Bearer");
        jwtProvider.GetInternalSchemes().Should().BeEmpty();
    }

    [Fact]
    public void AddAuthenticationBlock_WhenOnlyApiKeyEnabled_RegistersSemanticSchemeProviders()
    {
        // Arrange
        _services.RegisterCoreBlock();
        var apiKeyOnlyConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["VKBlocks:Authentication:Enabled"] = "true",
                ["VKBlocks:Authentication:DefaultScheme"] = "ApiKey",
                ["VKBlocks:Authentication:Jwt:Enabled"] = "false",
                ["VKBlocks:Authentication:ApiKey:Enabled"] = "true"
            })
            .Build();

        // Act
        _services.AddVKAuthenticationBlock(apiKeyOnlyConfig).AddVKApiKey();
        using var serviceProvider = _services.BuildServiceProvider();
        var providers = serviceProvider.GetServices<IVKSemanticSchemeProvider>().ToList();

        // Assert
        providers.Should().NotBeEmpty();
        var apiProvider = providers.Should().ContainSingle(p => p.GetType().Name.Contains("ApiKey")).Subject;
        apiProvider.GetUserSchemes().Should().BeEmpty();
        apiProvider.GetServiceSchemes().Should().Contain("ApiKey");
        apiProvider.GetInternalSchemes().Should().Contain("ApiKey");
    }

    [Fact]
    public void AddAuthenticationBlock_WhenOAuthEnabled_RegistersSemanticSchemeProviders()
    {
        // Arrange
        _services.RegisterCoreBlock();
        var oauthConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["VKBlocks:Authentication:Enabled"] = "true",
                ["VKBlocks:Authentication:DefaultScheme"] = "Bearer",
                ["VKBlocks:Authentication:OAuth:Enabled"] = "true",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:Enabled"] = "true",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:ClientId"] = "test-id",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:ClientSecret"] = "test-secret",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:Authority"] = "https://github.com",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:CallbackPath"] = "/cb"
            })
            .Build();

        // Act
        _services.AddVKAuthenticationBlock(oauthConfig).AddVKOAuth();
        using var serviceProvider = _services.BuildServiceProvider();
        var providers = serviceProvider.GetServices<IVKSemanticSchemeProvider>().ToList();

        // Assert
        var oauthProvider = providers.Should().ContainSingle(p => p.GetType().Name.Contains("OAuth")).Subject;
        oauthProvider.GetUserSchemes().Should().Contain("GitHub");
    }

    [Fact]
    public void BuilderExtensions_WithCustomImplementations_ShouldOverrideDefaults()
    {
        // Arrange
        _services.RegisterCoreBlock();

        // Act
        _services.AddVKAuthenticationBlock(_configuration)
            .WithJwtRefreshTokenValidator<TestJwtRefreshTokenValidator>()
            .WithJwtTokenRevocationProvider<TestJwtTokenRevocationProvider>()
            .WithApiKeyRevocationProvider<TestApiKeyRevocationProvider>()
            .WithApiKeyRateLimiter<TestApiKeyRateLimiter>();

        using var serviceProvider = _services.BuildServiceProvider();

        // Assert
        serviceProvider.GetService<IVKJwtRefreshValidator>().Should().BeOfType<TestJwtRefreshTokenValidator>();
        serviceProvider.GetService<IVKJwtRevocationProvider>().Should().BeOfType<TestJwtTokenRevocationProvider>();
        serviceProvider.GetService<IVKApiKeyRevocationProvider>().Should().BeOfType<TestApiKeyRevocationProvider>();
        serviceProvider.GetService<IVKApiKeyRateLimiter>().Should().BeOfType<TestApiKeyRateLimiter>();
    }

    [Fact]
    public void BuilderExtensions_TryAddOAuthMapper_ShouldRegisterKeyed()
    {
        // Arrange
        _services.RegisterCoreBlock();

        // Act
        _services.AddVKAuthenticationBlock(_configuration)
            .TryAddOAuthMapper<TestOAuthMapper>("TestProvider");

        using var serviceProvider = _services.BuildServiceProvider();
        var mapper = serviceProvider.GetKeyedService<IVKOAuthClaimsMapper>("TestProvider");

        // Assert
        mapper.Should().NotBeNull().And.BeOfType<TestOAuthMapper>();
    }

    [Fact]
    public void AddAuthenticationBlock_WithExplicitSchemeNames_ShouldUseThem()
    {
        // Arrange
        _services.RegisterCoreBlock();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["VKBlocks:Authentication:Enabled"] = "true",
                ["VKBlocks:Authentication:OAuth:Enabled"] = "true",
                ["VKBlocks:Authentication:OAuth:Providers:MyProvider:Enabled"] = "true",
                ["VKBlocks:Authentication:OAuth:Providers:MyProvider:SchemeName"] = "CustomScheme",
                ["VKBlocks:Authentication:OAuth:Providers:MyProvider:ClientId"] = "id",
                ["VKBlocks:Authentication:OAuth:Providers:MyProvider:ClientSecret"] = "secret",
                ["VKBlocks:Authentication:OAuth:Providers:MyProvider:Authority"] = "auth",
                ["VKBlocks:Authentication:OAuth:Providers:MyProvider:CallbackPath"] = "/cb"
            })
            .Build();

        // Act
        _services.AddVKAuthenticationBlock(config).AddVKOAuth();
        using var serviceProvider = _services.BuildServiceProvider();
        // Skip direct Policy check in Authentication tests as it's now an Authorization responsibility.
        var providers = serviceProvider.GetServices<IVKSemanticSchemeProvider>().ToList();

        // Assert
        providers.Should().NotBeEmpty();
        providers.Any(p => p.GetUserSchemes().Contains("CustomScheme")).Should().BeTrue();
    }

    [Fact]
    public void AddAuthenticationBlock_WhenMultipleFeaturesEnabled_RegistersCombinedPolicies()
    {
        // Arrange
        _services.RegisterCoreBlock();
        var combinedConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["VKBlocks:Authentication:Enabled"] = "true",
                ["VKBlocks:Authentication:DefaultScheme"] = "Bearer",
                ["VKBlocks:Authentication:Jwt:Enabled"] = "true",
                ["VKBlocks:Authentication:Jwt:Issuer"] = "test-issuer",
                ["VKBlocks:Authentication:Jwt:Audience"] = "test-audience",
                ["VKBlocks:Authentication:Jwt:SecretKey"] = "SuperSecretKeyThatIsLongEnoughToPassValidation",
                ["VKBlocks:Authentication:ApiKey:Enabled"] = "true",
                ["VKBlocks:Authentication:OAuth:Enabled"] = "true",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:Enabled"] = "true",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:ClientId"] = "test-id",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:ClientSecret"] = "test-secret",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:Authority"] = "https://github.com",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:CallbackPath"] = "/cb"
            })
            .Build();

        // Act
        _services.AddVKAuthenticationBlock(combinedConfig)
            .AddVKJwt()
            .AddVKApiKey()
            .AddVKOAuth();
        using var serviceProvider = _services.BuildServiceProvider();
        var providers = serviceProvider.GetServices<IVKSemanticSchemeProvider>().ToList();

        // Assert
        providers.Should().HaveCount(3); // Jwt, ApiKey, OAuth
    }

    [Fact]
    public void AddAuthenticationBlock_WithOAuthProviders_ShouldRegisterIndividualPolicies()
    {
        // Arrange
        _services.RegisterCoreBlock();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["VKBlocks:Authentication:Enabled"] = "true",
                ["VKBlocks:Authentication:OAuth:Enabled"] = "true",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:Enabled"] = "true",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:ClientId"] = "id",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:ClientSecret"] = "secret",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:Authority"] = "auth",
                ["VKBlocks:Authentication:OAuth:Providers:GitHub:CallbackPath"] = "/cb"
            })
            .Build();

        // Act
        _services.AddVKAuthenticationBlock(config).AddVKOAuth();
        using var serviceProvider = _services.BuildServiceProvider();
        var providers = serviceProvider.GetServices<IVKSemanticSchemeProvider>().ToList();

        // Assert
        var provider = providers.Should().ContainSingle(p => p.GetType().Name.Contains("OAuth")).Subject;
        provider.GetUserSchemes().Should().Contain("GitHub");
    }

    [Fact]
    public void BuilderExtensions_WithJwtTokenRevocationProvider_ShouldRegisterAsSingleton()
    {
        // Arrange
        _services.RegisterCoreBlock();

        // Act
        _services.AddVKAuthenticationBlock(_configuration)
            .WithJwtTokenRevocationProvider<TestJwtTokenRevocationProvider>();

        using var serviceProvider = _services.BuildServiceProvider();
        var descriptor = _services.FirstOrDefault(d => d.ServiceType == typeof(IVKJwtRevocationProvider));

        // Assert
        descriptor.Should().NotBeNull();
        descriptor!.Lifetime.Should().Be(ServiceLifetime.Singleton);
        descriptor.ImplementationType.Should().Be<TestJwtTokenRevocationProvider>();
    }

    [Fact]
    public void BuilderExtensions_TryAddClaimsProvider_CheckIdempotency()
    {
        // Arrange
        _services.RegisterCoreBlock();
        var builder = _services.AddVKAuthenticationBlock(_configuration);

        // Act
        builder.TryAddClaimsProvider<TestClaimsProvider1>();
        var countMid = _services.Count;
        builder.TryAddClaimsProvider<TestClaimsProvider1>(); // Should be ignored

        // Assert
        _services.Count.Should().Be(countMid);
    }
}

internal static class CoreTestExtensions
{
    public static void RegisterCoreBlock(this IServiceCollection services)
    {
        // Minimal registration to satisfy IsVKBlockRegistered<VKCoreBlock>
        services.AddVKBlockMarker<VKCoreBlock>();
    }
}

// Test Dummies
internal sealed class TestJwtRefreshTokenValidator : IVKJwtRefreshValidator
{
    public ValueTask<VKResult<bool>> ValidateTokenRotationAsync(string tokenJti, string familyId, CancellationToken ct = default)
        => ValueTask.FromResult(VKResult.Success(true));
}

internal sealed class TestApiKeyRateLimiter : IVKApiKeyRateLimiter
{
    public ValueTask<bool> IsAllowedAsync(Guid keyId, int limit, int windowSeconds, CancellationToken ct = default)
        => ValueTask.FromResult(true);
}

internal sealed class TestJwtTokenRevocationProvider : IVKJwtRevocationProvider
{
    public ValueTask<bool> IsRevokedAsync(string jti, CancellationToken ct = default) => ValueTask.FromResult(false);
    public ValueTask RevokeAsync(string jti, TimeSpan ttl, CancellationToken ct = default) => ValueTask.CompletedTask;
    public ValueTask<bool> IsUserRevokedAsync(string userId, CancellationToken ct = default) => ValueTask.FromResult(false);
    public ValueTask RevokeUserAsync(string userId, TimeSpan ttl, CancellationToken ct = default) => ValueTask.CompletedTask;
}

internal sealed class TestApiKeyRevocationProvider : IVKApiKeyRevocationProvider
{
    public ValueTask<bool> IsRevokedAsync(string keyId, CancellationToken ct = default) => ValueTask.FromResult(false);
    public ValueTask RevokeAsync(string keyId, TimeSpan ttl, CancellationToken ct = default) => ValueTask.CompletedTask;
}

internal sealed class TestOAuthMapper : IVKOAuthClaimsMapper
{
    public IEnumerable<System.Security.Claims.Claim> MapToClaims(VKExternalIdentity userInfo) => Enumerable.Empty<System.Security.Claims.Claim>();
}

internal sealed class TestClaimsProvider1 : IVKClaimsProvider
{
    public ValueTask<IEnumerable<System.Security.Claims.Claim>> GetUserClaimsAsync(string userId, CancellationToken ct = default)
        => ValueTask.FromResult(Enumerable.Empty<System.Security.Claims.Claim>());
}

internal sealed class TestClaimsProvider2 : IVKClaimsProvider
{
    public ValueTask<IEnumerable<System.Security.Claims.Claim>> GetUserClaimsAsync(string userId, CancellationToken ct = default)
        => ValueTask.FromResult(Enumerable.Empty<System.Security.Claims.Claim>());
}

// Trigger Source Generator for GitHub provider policy
[VKOAuthProvider("GitHub")]
internal sealed class GitHubProviderMarker;


