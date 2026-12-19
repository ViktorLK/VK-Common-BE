using VK.Tools.SourceGenerators;

namespace VK.Tools.SourceGenerators.UnitTests.Authorization;

public sealed class EnumPolicyGeneratorTests
{
    [Fact]
    public Task Verify_EnumPolicy_GeneratedCode()
    {
        // Arrange
        const string source = """
using System;

namespace VK.Blocks.Authorization.Features.DynamicPolicies.Metadata
{
    public enum AuthorizationOperator { Equals, GreaterThanOrEqual, LessThanOrEqual, In }

    [AttributeUsage(AttributeTargets.Enum)]
    public class GeneratePolicyAttribute : Attribute
    {
        public AuthorizationOperator Operator { get; set; } = AuthorizationOperator.Equals;
    }
}

namespace VK.Blocks.TestApp.Authorization
{
    using VK.Blocks.Authorization.Features.DynamicPolicies.Metadata;

    [GeneratePolicy]
    public enum UserRoles
    {
        Admin = 1,
        User = 2
    }
}
""";

        var generator = new EnumPolicyGenerator();

        // Act
        var driver = GeneratorTestHelper.RunGenerator(source, generator, assemblyName: "VK.Blocks.Authorization.UnitTests");

        // Assert
        var runResult = driver.GetRunResult();
        Assert.Single(runResult.GeneratedTrees);
        return Verify(driver);
    }
}





