using VK.Tools.SourceGenerators;

namespace VK.Tools.SourceGenerators.UnitTests.Authorization;

public sealed class MinimumRankGeneratorTests
{
    [Fact]
    public Task Verify_EmployeeRank_GeneratedCode()
    {
        // Arrange
        const string source = """
using System;

namespace VK.Blocks.Authorization
{
    [AttributeUsage(AttributeTargets.Enum)]
    public sealed class VKGenerateRankAuthorizeAttribute : Attribute { }

    [VKGenerateRankAuthorize]
    public enum EmployeeRank
    {
        Junior = 0,
        Mid = 1,
        Senior = 2,
        Lead = 3,
        Principal = 4
    }
}
""";

        var generator = new MinimumRankGenerator();

        // Act
        var driver = GeneratorTestHelper.RunGenerator(source, generator, assemblyName: "VK.Blocks.Authorization.UnitTests");

        // Assert
        var runResult = driver.GetRunResult();
        Assert.Single(runResult.GeneratedTrees);
        return Verify(driver);
    }
}





