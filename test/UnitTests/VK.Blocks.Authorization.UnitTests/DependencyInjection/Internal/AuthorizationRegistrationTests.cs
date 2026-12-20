using System.Collections.Generic;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VK.Blocks.Authorization.InternalNetwork.Internal;
using VK.Blocks.Authorization.Permissions.Internal;
using VK.Blocks.Authorization.Roles.Internal;
using VK.Blocks.Authorization.TenantIsolation.Internal;
using VK.Blocks.Authorization.WorkingHours.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.UnitTests.DependencyInjection.Internal;

public sealed class AuthorizationRegistrationTests
{
    private readonly ServiceCollection _services = new();
    private readonly IConfiguration _configuration;

    public AuthorizationRegistrationTests()
    {
        var configBuilder = new ConfigurationBuilder();
        configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["VKBlocks:Authorization:Enabled"] = "true",
            ["VKBlocks:Authorization:RoleClaimType"] = "role",
            ["VKBlocks:Authorization:PermissionClaimType"] = "perm",
            ["VKBlocks:Authorization:TenantClaimType"] = "tenant",
            ["VKBlocks:Authorization:RankClaimType"] = "rank",
            ["VKBlocks:Authorization:InternalNetwork:InternalCidrs:0"] = "127.0.0.1/32",
            ["Authorization:AuthorizationDefaults:RoleClaimType"] = "role",
            ["Authorization:AuthorizationDefaults:TenantClaimType"] = "tenant",
            ["Authorization:AuthorizationDefaults:RankClaimType"] = "rank"
        });
        _configuration = configBuilder.Build();

        _services.AddLogging();
        _services.AddAuthorization();
        _services.AddHttpContextAccessor();
    }

    [Fact]
    public void AddAuthorizationBlock_WhenCoreNotRegistered_ShouldThrow()
    {
        // Act
        var act = () => _services.AddVKAuthorizationBlock(_configuration);

        // Assert
        act.Should().Throw<VKDependencyException>();
    }

    [Fact]
    public void AddAuthorizationBlock_WhenEnabled_ShouldRegisterCoreServices()
    {
        // Arrange
        _services.AddVKCoreBlock(_configuration);

        // Act
        _services.AddVKAuthorizationBlock(_configuration)
                 .AddVKAuthorizationDefaultFeatures();

        // Assert
        var provider = _services.BuildServiceProvider();

        // Marker
        provider.GetRequiredService<VKAuthorizationBlock>().Should().NotBeNull();

        // Handlers
        var handlers = provider.GetServices<IAuthorizationHandler>();
        handlers.Should().Contain(h => h is RoleHandler);
        handlers.Should().Contain(h => h is PermissionHandler);
        handlers.Should().Contain(h => h is TenantAuthorizationHandler);
        handlers.Should().Contain(h => h is InternalNetworkAuthorizationHandler);
        handlers.Should().Contain(h => h is WorkingHoursAuthorizationHandler);

        // Providers/Evaluators
        provider.GetService<IVKWorkingHoursProvider>().Should().NotBeNull();
        provider.GetService<IVKTenantEvaluator>().Should().NotBeNull();
        provider.GetService<IVKDynamicPoliciesEvaluator>().Should().NotBeNull();
        provider.GetService<IVKDynamicPoliciesProvider>().Should().NotBeNull();

        // Option Binding Assertions
        var defaultsOptions = provider.GetRequiredService<IOptions<VKAuthorizationOptions>>().Value;
        defaultsOptions.RoleClaimType.Should().Be("role");
        defaultsOptions.TenantClaimType.Should().Be("tenant");
        defaultsOptions.RankClaimType.Should().Be("rank");
    }

    [Fact]
    public void AddAuthorizationBlock_WhenDisabled_ShouldOnlyRegisterOptions()
    {
        // Arrange
        var disabledConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["VKBlocks:Authorization:Enabled"] = "false" })
            .Build();
        _services.AddVKCoreBlock(disabledConfig);

        // Act
        _services.AddVKAuthorizationBlock(disabledConfig);

        // Assert
        var provider = _services.BuildServiceProvider();

        // Options should be there
        provider.GetRequiredService<IOptions<VKAuthorizationOptions>>().Value.Enabled.Should().BeFalse();

        // Block should be marked as registered even if disabled (AP.02)
        provider.GetService<VKAuthorizationBlock>().Should().NotBeNull();
        provider.GetService<IVKTenantEvaluator>().Should().BeNull();
    }

    [Fact]
    public void AddAuthorizationBlock_IsIdempotent()
    {
        // Arrange
        _services.AddVKCoreBlock(_configuration);

        // Act
        _services.AddVKAuthorizationBlock(_configuration);
        _services.AddVKAuthorizationBlock(_configuration); // Second call

        // Assert
        var provider = _services.BuildServiceProvider();
        provider.GetServices<VKAuthorizationBlock>().Should().HaveCount(1);
    }
}



