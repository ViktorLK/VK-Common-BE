using System;
using FluentAssertions;
using Microsoft.Extensions.Options;
using VK.Blocks.Authorization.Common.DependencyInjection.Internal;

namespace VK.Blocks.Authorization.UnitTests.DependencyInjection.Internal;

public sealed class AuthorizationOptionsValidatorTests
{
    private readonly IValidateOptions<VKAuthorizationOptions> _validator = new VKAuthorizationBlock.OptionsValidator();

    [Fact]
    public void Validate_WhenDisabled_ShouldSucceed()
    {
        // Arrange
        var options = new VKAuthorizationOptions { Enabled = false };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        result.Should().Be(ValidateOptionsResult.Success);
    }

    [Fact]
    public void Validate_WhenEnabled_ShouldSucceed()
    {
        // Arrange
        var options = new VKAuthorizationOptions { Enabled = true };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        result.Should().Be(ValidateOptionsResult.Success);
    }

    [Fact]
    public void Validate_WhenNull_ShouldFail()
    {
        // Arrange & Act
        var act = () => _validator.Validate(null, null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("options");
    }

    [Fact]
    public void ValidateDefaults_WhenAllValid_ShouldSucceed()
    {
        // Arrange
        IValidateOptions<VKAuthorizationOptions> validator = new VKAuthorizationBlock.OptionsValidator();
        var options = new VKAuthorizationOptions
        {
            RoleClaimType = "role",
            SuperAdminRole = "SuperAdmin"
        };

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Should().Be(ValidateOptionsResult.Success);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void ValidateDefaults_WhenRoleClaimTypeMissing_ShouldFail(string? invalidValue)
    {
        // Arrange
        IValidateOptions<VKAuthorizationOptions> validator = new VKAuthorizationBlock.OptionsValidator();
        var options = new VKAuthorizationOptions
        {
            RoleClaimType = invalidValue!
        };

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Failed.Should().BeTrue();
        result.Failures.Should().ContainMatch("*RoleClaimType*");
    }

    [Fact]
    public void ValidateDefaults_WhenSuperAdminRoleEmpty_ShouldFail()
    {
        // Arrange
        IValidateOptions<VKAuthorizationOptions> validator = new VKAuthorizationBlock.OptionsValidator();
        var options = new VKAuthorizationOptions
        {
            SuperAdminRole = " "
        };

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Failed.Should().BeTrue();
        result.Failures.Should().ContainMatch("*SuperAdminRole*");
    }
}




