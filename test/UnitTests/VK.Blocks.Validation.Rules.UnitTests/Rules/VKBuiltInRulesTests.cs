using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using VK.Blocks.Testing;
using VK.Blocks.Validation.Rules;
using Xunit;

namespace VK.Blocks.Validation.Rules.UnitTests.Rules;

public sealed class VKBuiltInRulesTests : VKUnitTestBase<VKBuiltInRulesTests>
{
    private enum SampleEnum { One = 1, Two = 2 }

    [Theory]
    [InlineData("valid@example.com", true)]
    [InlineData("not-an-email", false)]
    [InlineData("", true)] // Empty strings handled by NotEmpty
    public void Email_ShouldValidateEmailFormat(string email, bool expected)
    {
        var result = VKBuiltInRules.Email(email);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("hello", 1, 10, true)]
    [InlineData("toolongstring", 1, 5, false)]
    public void Length_ShouldValidateStringLength(string value, int min, int max, bool expected)
    {
        var result = VKBuiltInRules.Length(value, min, max);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(5, 1, 10, true)]
    [InlineData(15, 1, 10, false)]
    public void Range_ShouldValidateComparableRange(int value, int min, int max, bool expected)
    {
        var result = VKBuiltInRules.Range(value, min, max);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void IsInEnum_ShouldValidateEnumValues()
    {
        Assert.True(VKBuiltInRules.IsInEnum(SampleEnum.One));
        Assert.False(VKBuiltInRules.IsInEnum((SampleEnum)99));
    }
}
