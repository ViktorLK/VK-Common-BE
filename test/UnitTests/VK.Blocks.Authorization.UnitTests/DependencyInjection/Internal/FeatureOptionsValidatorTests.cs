using System.Collections.Generic;
using FluentAssertions;
using Microsoft.Extensions.Options;
using VK.Blocks.Authorization.InternalNetwork.Internal;
using VK.Blocks.Authorization.MinimumRank.Internal;
using VK.Blocks.Authorization.Permissions.Internal;
using VK.Blocks.Authorization.Roles.Internal;
using VK.Blocks.Authorization.TenantIsolation.Internal;
using VK.Blocks.Authorization.WorkingHours.Internal;

namespace VK.Blocks.Authorization.UnitTests.DependencyInjection.Internal;

public sealed class FeatureOptionsValidatorTests
{
    [Fact]
    public void InternalNetworkValidator_WhenAllValid_ShouldSucceed()
    {
        IValidateOptions<VKInternalNetworkOptions> validator = new InternalNetworkFeature.FeatureOptionsValidator();
        var options = new VKInternalNetworkOptions
        {
            Enabled = true,
            InternalCidrs = ["127.0.0.1/32", "10.0.0.0/8", "::1/128"]
        };

        var result = validator.Validate(null, options);

        result.Should().Be(ValidateOptionsResult.Success);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1/33")]
    [InlineData("::1/129")]
    public void InternalNetworkValidator_WhenInvalidCidr_ShouldFail(string? invalidCidr)
    {
        IValidateOptions<VKInternalNetworkOptions> validator = new InternalNetworkFeature.FeatureOptionsValidator();
        var options = new VKInternalNetworkOptions
        {
            Enabled = true,
            InternalCidrs = invalidCidr is null ? null! : [invalidCidr]
        };

        var result = validator.Validate(null, options);

        result.Failed.Should().BeTrue();
    }

    [Fact]
    public void MinimumRankValidator_ShouldAlwaysSucceedIfEnabled()
    {
        IValidateOptions<VKMinimumRankOptions> validator = new MinimumRankFeature.FeatureOptionsValidator();
        var options = new VKMinimumRankOptions { Enabled = true };

        var result = validator.Validate(null, options);

        result.Should().Be(ValidateOptionsResult.Success);
    }

    [Fact]
    public void PermissionValidator_ShouldAlwaysSucceedIfEnabled()
    {
        IValidateOptions<VKPermissionOptions> validator = new PermissionsFeature.FeatureOptionsValidator();
        var options = new VKPermissionOptions { Enabled = true };

        var result = validator.Validate(null, options);

        result.Should().Be(ValidateOptionsResult.Success);
    }

    [Fact]
    public void RoleValidator_ShouldAlwaysSucceedIfEnabled()
    {
        IValidateOptions<VKRoleOptions> validator = new RolesFeature.FeatureOptionsValidator();
        var options = new VKRoleOptions { Enabled = true };

        var result = validator.Validate(null, options);

        result.Should().Be(ValidateOptionsResult.Success);
    }

    [Fact]
    public void TenantIsolationValidator_ShouldAlwaysSucceedIfEnabled()
    {
        IValidateOptions<VKTenantIsolationOptions> validator = new TenantIsolationFeature.FeatureOptionsValidator();
        var options = new VKTenantIsolationOptions { Enabled = true };

        var result = validator.Validate(null, options);

        result.Should().Be(ValidateOptionsResult.Success);
    }

    [Fact]
    public void WorkingHoursValidator_ShouldAlwaysSucceedIfEnabled()
    {
        IValidateOptions<VKWorkingHoursOptions> validator = new WorkingHoursFeature.FeatureOptionsValidator();
        var options = new VKWorkingHoursOptions { Enabled = true };

        var result = validator.Validate(null, options);

        result.Should().Be(ValidateOptionsResult.Success);
    }
}
