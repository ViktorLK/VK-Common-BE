using System.Linq;
using FluentAssertions;
using VK.Tools.SourceGenerators.Domain;
using VK.Tools.SourceGenerators.Extensions;
using VK.Tools.SourceGenerators.Mapping;

namespace VK.Tools.SourceGenerators.UnitTests.Domain;

public sealed class DomainAndMappingP2Tests
{
    [Fact]
    public void VKEnumExtensionsGenerator_EmitsFastToStringAndFastTryParseAndCompilesCleanly()
    {
        const string source = """
namespace VK.Blocks.Sample;

public enum PaymentStatus
{
    Pending = 0,
    Captured = 1,
    Refunded = 2
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: null,
            new VKEnumExtensionsGenerator());

        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("public static partial class PaymentStatusExtensions");
        generated.Should().Contain("FastToString(this PaymentStatus value)");
        generated.Should().Contain("FastTryParse(string? value, out PaymentStatus result)");
        generated.Should().Contain("nameof(PaymentStatus.Captured)");
    }

    [Fact]
    public void VKMapperGenerator_WithMatchingProperties_EmitsMapperAndCompilesCleanly()
    {
        const string source = """
using System;

namespace VK.Blocks.Core
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class VKMapperAttribute(Type sourceType, Type destinationType) : Attribute
    {
        public Type SourceType { get; } = sourceType;
        public Type DestinationType { get; } = destinationType;
    }

    public interface IVKMapper<TSource, TDestination>
    {
        TDestination Map(TSource source);
    }
}

namespace VK.Blocks.Sample
{
    using VK.Blocks.Core;

    public sealed class SourceUser
    {
        public int Id { get; set; }
        public string DisplayName { get; set; } = string.Empty;
    }

    public sealed class DestUserDto
    {
        public int Id { get; set; }
        public string DisplayName { get; set; } = string.Empty;
    }

    [VKMapper(typeof(SourceUser), typeof(DestUserDto))]
    public sealed partial class UserDtoMapper;
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: null,
            new VKMapperGenerator());

        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("IVKMapper<VK.Blocks.Sample.SourceUser, VK.Blocks.Sample.DestUserDto>");
        generated.Should().Contain("Id = source.Id");
        generated.Should().Contain("DisplayName = source.DisplayName");
    }

    [Theory]
    [InlineData("user-profile.name", "User_profile_name")]
    [InlineData("123_invalid", "_123_invalid")]
    [InlineData("class", "Class")]
    [InlineData("", "_")]
    public void IdentifierUtilities_ToSafeIdentifier_SanitizesInvalidCharacters(string input, string expected)
    {
        IdentifierUtilities.ToSafeIdentifier(input).Should().Be(expected);
    }

    [Theory]
    [InlineData("order_item_id", "Order_item_id")]
    [InlineData("http-status-code", "Http-status-code")]
    [InlineData("alreadyPascal", "AlreadyPascal")]
    [InlineData("", "")]
    public void IdentifierUtilities_ToPascalCase_CapitalizesLeadingCharacter(string input, string expected)
    {
        IdentifierUtilities.ToPascalCase(input).Should().Be(expected);
    }

    [Theory]
    [InlineData("OrderItemId", "order_item_id")]
    [InlineData("HTTPStatus", "http_status")]
    [InlineData("Simple", "simple")]
    [InlineData("", "")]
    public void IdentifierUtilities_ToSnakeCase_ConvertsPascalAndAcronyms(string input, string expected)
    {
        IdentifierUtilities.ToSnakeCase(input).Should().Be(expected);
    }
}
