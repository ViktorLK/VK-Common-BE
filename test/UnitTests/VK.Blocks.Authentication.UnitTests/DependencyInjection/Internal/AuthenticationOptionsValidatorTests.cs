using System;
using FluentAssertions;
using Microsoft.Extensions.Options;
using VK.Blocks.Authentication.Common.DependencyInjection.Internal;

namespace VK.Blocks.Authentication.UnitTests.DependencyInjection.Internal;

public sealed class AuthenticationOptionsValidatorTests
{
    private readonly IValidateOptions<VKAuthenticationOptions> _sut;

    public AuthenticationOptionsValidatorTests()
    {
        _sut = new VKAuthenticationBlock.OptionsValidator();
    }

    [Fact]
    public void Validate_WhenDefaultOptions_ShouldReturnSuccess()
    {
        // Arrange
        var options = new VKAuthenticationOptions();

        // Act
        var result = _sut.Validate(null, options);

        // Assert
        result.Should().Be(ValidateOptionsResult.Success);
    }

    [Fact]
    public void Validate_WhenNull_ShouldThrowArgumentNullException()
    {
        // Act
        var act = () => _sut.Validate(null, null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("options");
    }
}
