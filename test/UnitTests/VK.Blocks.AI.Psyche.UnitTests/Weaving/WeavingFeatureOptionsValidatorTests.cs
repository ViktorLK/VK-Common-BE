namespace VK.Blocks.AI.Psyche.UnitTests.Weaving;

/// <summary>
/// Unit tests for WeavingFeature options validation.
/// Follows BB.05 and DL.01.
/// </summary>
public sealed class WeavingFeatureOptionsValidatorTests
{
    private readonly WeavingFeature.FeatureOptionsValidator _validator = new();

    [Fact]
    public void Validate_WhenOptionsAreValid_ReturnsSuccess()
    {
        // Arrange
        var options = new VKWeavingOptions
        {
            MaxContextBudget = 4096,
            ResponseReservedTokens = 2048
        };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_WhenMaxContextBudgetIsZeroOrNegative_ReturnsFail()
    {
        // Arrange
        var options = new VKWeavingOptions
        {
            MaxContextBudget = 0
        };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("MaxContextBudget must be greater than 0");
    }

    [Fact]
    public void Validate_WhenResponseReservedTokensIsNegative_ReturnsFail()
    {
        // Arrange
        var options = new VKWeavingOptions
        {
            ResponseReservedTokens = -1
        };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("ResponseReservedTokens cannot be negative");
    }

    [Fact]
    public void Validate_WhenSegmentSeparatorIsNullOrEmpty_ReturnsFail()
    {
        // Arrange
        var optionsNull = new VKWeavingOptions { SegmentSeparator = null! };
        var optionsEmpty = new VKWeavingOptions { SegmentSeparator = string.Empty };

        // Act
        var resNull = _validator.Validate(null, optionsNull);
        var resEmpty = _validator.Validate(null, optionsEmpty);

        // Assert
        resNull.Failed.Should().BeTrue();
        resNull.FailureMessage.Should().Contain("SegmentSeparator cannot be null or empty");

        resEmpty.Failed.Should().BeTrue();
        resEmpty.FailureMessage.Should().Contain("SegmentSeparator cannot be null or empty");
    }

    [Fact]
    public void Validate_WhenMaxReplacementLengthIsZeroOrNegative_ReturnsFail()
    {
        // Arrange
        var optionsZero = new VKWeavingOptions { MaxReplacementLength = 0 };
        var optionsNegative = new VKWeavingOptions { MaxReplacementLength = -1 };

        // Act
        var resZero = _validator.Validate(null, optionsZero);
        var resNegative = _validator.Validate(null, optionsNegative);

        // Assert
        resZero.Failed.Should().BeTrue();
        resZero.FailureMessage.Should().Contain("MaxReplacementLength must be greater than 0");

        resNegative.Failed.Should().BeTrue();
        resNegative.FailureMessage.Should().Contain("MaxReplacementLength must be greater than 0");
    }
}
