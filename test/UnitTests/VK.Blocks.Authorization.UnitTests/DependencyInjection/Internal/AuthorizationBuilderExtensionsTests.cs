using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VK.Blocks.Authorization.DynamicPolicies;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.UnitTests.DependencyInjection.Internal;

public sealed class AuthorizationBuilderExtensionsTests
{
    private readonly ServiceCollection _services;
    private readonly IConfiguration _configuration;

    public AuthorizationBuilderExtensionsTests()
    {
        _services = new ServiceCollection();
        _services.AddLogging();
        _services.AddAuthorization();

        _configuration = new ConfigurationBuilder().Build();
    }

    [Fact]
    public void AddAuthorizationFeatures_WhenMinimumRankDisabled_ShouldRegisterCorePoliciesOnly()
    {
        // Arrange
        _services.AddVKBlockMarker<VKCoreBlock>();

        // Act
        _services.AddVKAuthorizationBlock(_configuration)
            .AddVKWorkingHours(o => o with { Enabled = true })
            .AddVKInternalNetwork(o => o with { Enabled = true })
            .AddVKMinimumRank(o => o with { Enabled = false });

        // Assert
        var serviceProvider = _services.BuildServiceProvider();
        var authOptions = serviceProvider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

        authOptions.GetPolicy(VKAuthorizationPolicies.WorkingHoursOnly).Should().NotBeNull();
        authOptions.GetPolicy(VKAuthorizationPolicies.InternalNetworkOnly).Should().NotBeNull();
        authOptions.GetPolicy(VKAuthorizationPolicies.SeniorAndAbove).Should().BeNull();
    }

    [Fact]
    public void AddAuthorizationFeatures_WhenMinimumRankEnabled_ShouldRegisterSeniorPolicy()
    {
        // Arrange
        _services.AddVKBlockMarker<VKCoreBlock>();

        // Act
        _services.AddVKAuthorizationBlock(_configuration)
            .AddVKMinimumRank(o => o with { Enabled = true });

        // Assert
        var serviceProvider = _services.BuildServiceProvider();
        var authOptions = serviceProvider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

        authOptions.GetPolicy(VKAuthorizationPolicies.SeniorAndAbove).Should().NotBeNull();
    }

    [Fact]
    public void AddAuthorizationFeatures_WhenAllOptionsEnabled_ShouldRegisterAllFeaturePolicies()
    {
        // Arrange
        _services.AddVKBlockMarker<VKCoreBlock>();

        // Act
        _services.AddVKAuthorizationBlock(_configuration)
            .AddVKWorkingHours(o => o with { Enabled = true })
            .AddVKInternalNetwork(o => o with { Enabled = true })
            .AddVKMinimumRank(o => o with { Enabled = true });

        // Assert
        var serviceProvider = _services.BuildServiceProvider();
        var authOptions = serviceProvider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

        authOptions.GetPolicy(VKAuthorizationPolicies.WorkingHoursOnly).Should().NotBeNull();
        authOptions.GetPolicy(VKAuthorizationPolicies.InternalNetworkOnly).Should().NotBeNull();
        authOptions.GetPolicy(VKAuthorizationPolicies.SeniorAndAbove).Should().NotBeNull();
    }

    [Fact]
    public void WithOverrides_ShouldReplaceDefaultImplementations()
    {
        // Arrange
        _services.AddVKBlockMarker<VKCoreBlock>();
        var blockBuilder = _services.AddVKAuthorizationBlock(_configuration);

        // Act
        blockBuilder
            .AddUserTenantProvider<StubTenantProvider>()
            .AddIpAddressProvider<StubIpProvider>()
            .AddPermissionProvider<StubPermissionProvider>()
            .AddRoleProvider<StubRoleProvider>()
            .AddRankProvider<StubRankProvider>()
            .AddWorkingHoursProvider<StubWorkingHoursProvider>()
            .AddDynamicPoliciesProvider<StubDynamicPoliciesProvider>()
            .AddPermissionEvaluator<StubPermissionEvaluator>()
            .AddRoleEvaluator<StubRoleEvaluator>()
            .AddTenantEvaluator<StubTenantEvaluator>()
            .AddInternalNetworkEvaluator<StubInternalNetworkEvaluator>()
            .AddMinimumRankEvaluator<StubMinimumRankEvaluator>()
            .AddWorkingHoursEvaluator<StubWorkingHoursEvaluator>()
            .AddDynamicPoliciesEvaluator<StubDynamicPoliciesEvaluator>()
            .AddPermissionStore<StubPermissionStore>()
            .AddSyncStateStore<StubSyncStore>();

        // Assert
        var provider = _services.BuildServiceProvider();

        provider.GetRequiredService<IVKUserTenantProvider>().Should().BeOfType<StubTenantProvider>();
        provider.GetRequiredService<IVKIpAddressProvider>().Should().BeOfType<StubIpProvider>();
        provider.GetRequiredService<IVKPermissionProvider>().Should().BeOfType<StubPermissionProvider>();
        provider.GetRequiredService<IVKRoleProvider>().Should().BeOfType<StubRoleProvider>();
        provider.GetRequiredService<IVKRankProvider>().Should().BeOfType<StubRankProvider>();
        provider.GetRequiredService<IVKWorkingHoursProvider>().Should().BeOfType<StubWorkingHoursProvider>();
        provider.GetRequiredService<IVKDynamicPoliciesProvider>().Should().BeOfType<StubDynamicPoliciesProvider>();
        provider.GetRequiredService<IVKPermissionEvaluator>().Should().BeOfType<StubPermissionEvaluator>();
        provider.GetRequiredService<IVKRoleEvaluator>().Should().BeOfType<StubRoleEvaluator>();
        provider.GetRequiredService<IVKTenantEvaluator>().Should().BeOfType<StubTenantEvaluator>();
        provider.GetRequiredService<IVKInternalNetworkEvaluator>().Should().BeOfType<StubInternalNetworkEvaluator>();
        provider.GetRequiredService<IVKMinimumRankEvaluator>().Should().BeOfType<StubMinimumRankEvaluator>();
        provider.GetRequiredService<IVKWorkingHoursEvaluator>().Should().BeOfType<StubWorkingHoursEvaluator>();
        provider.GetRequiredService<IVKDynamicPoliciesEvaluator>().Should().BeOfType<StubDynamicPoliciesEvaluator>();
        provider.GetRequiredService<IVKPermissionStore>().Should().BeOfType<StubPermissionStore>();
        provider.GetRequiredService<IVKSyncStateStore>().Should().BeOfType<StubSyncStore>();
    }

    #region Stubs

    internal sealed class StubTenantProvider : IVKUserTenantProvider { public string? GetUserTenantId(System.Security.Claims.ClaimsPrincipal user) => null; }
    internal sealed class StubIpProvider : IVKIpAddressProvider { public System.Net.IPAddress? GetRemoteIpAddress() => null; }
    internal sealed class StubPermissionProvider : IVKPermissionProvider { public ValueTask<VKResult<bool>> HasPermissionAsync(System.Security.Claims.ClaimsPrincipal user, string permission, System.Threading.CancellationToken ct = default) => ValueTask.FromResult(VKResult.Success(false)); }
    internal sealed class StubRoleProvider : IVKRoleProvider { public ValueTask<VKResult<bool>> IsInRoleAsync(System.Security.Claims.ClaimsPrincipal user, string role, System.Threading.CancellationToken ct = default) => ValueTask.FromResult(VKResult.Success(false)); }
    internal sealed class StubRankProvider : IVKRankProvider { public ValueTask<string?> GetRankAsync(System.Security.Claims.ClaimsPrincipal user, System.Threading.CancellationToken ct = default) => ValueTask.FromResult<string?>(null); }
    internal sealed class StubWorkingHoursProvider : IVKWorkingHoursProvider { public ValueTask<(TimeOnly Start, TimeOnly End)?> GetWorkingHoursAsync(System.Security.Claims.ClaimsPrincipal user, System.Threading.CancellationToken ct = default) => ValueTask.FromResult<(TimeOnly, TimeOnly)?>(null); }
    internal sealed class StubDynamicPoliciesProvider : IVKDynamicPoliciesProvider { public ValueTask<VKResult<string?>> GetAttributeValueAsync(System.Security.Claims.ClaimsPrincipal user, string attributeName, System.Threading.CancellationToken cancellationToken = default) => ValueTask.FromResult(VKResult.Success<string?>(null)); }

    internal sealed class StubPermissionEvaluator : IVKPermissionEvaluator, IAuthorizationHandler
    {
        public ValueTask<VKResult<bool>> HasPermissionsAsync(System.Security.Claims.ClaimsPrincipal user, VKPermissionArgs? args = null, System.Threading.CancellationToken ct = default) => ValueTask.FromResult(VKResult.Success(false));
        public Task HandleAsync(AuthorizationHandlerContext context)
        {
            var sw = Stopwatch.StartNew();
            sw.RecordEvaluation("Stub", VKResult.Success(true));
            return Task.CompletedTask;
        }
    }
    internal sealed class StubRoleEvaluator : IVKRoleEvaluator, IAuthorizationHandler
    {
        public ValueTask<VKResult<bool>> HasRolesAsync(System.Security.Claims.ClaimsPrincipal user, VKRoleArgs? args = null, System.Threading.CancellationToken ct = default) => ValueTask.FromResult(VKResult.Success(false));
        public Task HandleAsync(AuthorizationHandlerContext context)
        {
            var sw = Stopwatch.StartNew();
            sw.RecordEvaluation("Stub", VKResult.Success(true));
            return Task.CompletedTask;
        }
    }
    internal sealed class StubTenantEvaluator : IVKTenantEvaluator, IAuthorizationHandler
    {
        public ValueTask<VKResult<bool>> HasSameTenantAsync(System.Security.Claims.ClaimsPrincipal user, VKTenantIsolationArgs? args = null, System.Threading.CancellationToken ct = default) => ValueTask.FromResult(VKResult.Success(false));
        public Task HandleAsync(AuthorizationHandlerContext context)
        {
            var sw = Stopwatch.StartNew();
            sw.RecordEvaluation("Stub", VKResult.Success(true));
            return Task.CompletedTask;
        }
    }
    internal sealed class StubInternalNetworkEvaluator : IVKInternalNetworkEvaluator, IAuthorizationHandler
    {
        public ValueTask<VKResult<bool>> IsInternalNetworkAsync(System.Security.Claims.ClaimsPrincipal? user = null, VKInternalNetworkArgs? args = null, System.Threading.CancellationToken ct = default) => ValueTask.FromResult(VKResult.Success(false));
        public Task HandleAsync(AuthorizationHandlerContext context)
        {
            var sw = Stopwatch.StartNew();
            sw.RecordEvaluation("Stub", VKResult.Success(true));
            return Task.CompletedTask;
        }
    }
    internal sealed class StubMinimumRankEvaluator : IVKMinimumRankEvaluator, IAuthorizationHandler
    {
        public ValueTask<VKResult<bool>> HasMinimumRankAsync(System.Security.Claims.ClaimsPrincipal user, VKMinimumRankArgs? args = null, System.Threading.CancellationToken ct = default) => ValueTask.FromResult(VKResult.Success(false));
        public Task HandleAsync(AuthorizationHandlerContext context)
        {
            var sw = Stopwatch.StartNew();
            sw.RecordEvaluation("Stub", VKResult.Success(true));
            return Task.CompletedTask;
        }
    }
    internal sealed class StubWorkingHoursEvaluator : IVKWorkingHoursEvaluator, IAuthorizationHandler
    {
        public ValueTask<VKResult<bool>> IsWithinWorkingHoursAsync(System.Security.Claims.ClaimsPrincipal user, VKWorkingHoursArgs? args = null, System.Threading.CancellationToken ct = default) => ValueTask.FromResult(VKResult.Success(false));
        public Task HandleAsync(AuthorizationHandlerContext context)
        {
            var sw = Stopwatch.StartNew();
            sw.RecordEvaluation("Stub", VKResult.Success(true));
            return Task.CompletedTask;
        }
    }
    internal sealed class StubDynamicPoliciesEvaluator : IVKDynamicPoliciesEvaluator, IAuthorizationHandler
    {
        public ValueTask<VKResult<bool>> EvaluateAsync(System.Security.Claims.ClaimsPrincipal user, VKDynamicPoliciesArgs? args = null, System.Threading.CancellationToken cancellationToken = default) => ValueTask.FromResult(VKResult.Success(false));
        public Task HandleAsync(AuthorizationHandlerContext context)
        {
            var sw = Stopwatch.StartNew();
            sw.RecordEvaluation("Stub", VKResult.Success(true));
            return Task.CompletedTask;
        }
    }

    internal sealed class StubPermissionStore : IVKPermissionStore
    {
        public ValueTask<VKResult> SyncPermissionsAsync(IEnumerable<VKPermission> permissions, System.Threading.CancellationToken ct = default) => ValueTask.FromResult(VKResult.Success());
        public ValueTask<VKResult<bool>> HasPermissionAsync(System.Security.Claims.ClaimsPrincipal user, string permission, System.Threading.CancellationToken ct = default) => ValueTask.FromResult(VKResult.Success(false));
    }
    internal sealed class StubSyncStore : IVKSyncStateStore
    {
        public ValueTask<string?> GetLastHashAsync(string key, System.Threading.CancellationToken ct = default) => ValueTask.FromResult<string?>(null);
        public ValueTask<VKResult> UpdateHashAsync(string key, string hash, System.Threading.CancellationToken ct = default) => ValueTask.FromResult(VKResult.Success());
    }

    #endregion
}

