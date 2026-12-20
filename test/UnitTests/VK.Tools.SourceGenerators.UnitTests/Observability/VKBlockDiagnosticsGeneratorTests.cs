using VK.Tools.SourceGenerators;

namespace VK.Tools.SourceGenerators.UnitTests.Observability;

public sealed class VKBlockDiagnosticsGeneratorTests
{
    [Fact]
    public Task Verify_VKBlockDiagnostics_GeneratedCode()
    {
        // Arrange
        const string source = """
using System;
using VK.Blocks.Core;

namespace VK.Blocks.TestModule.Diagnostics
{
    public sealed class TestBlock
    {
        public const string BlockIdentifier = "VK.Blocks.TestBlock";
        public const string BlockVersion = "2.1.0";
    }

    [VKBlockDiagnostics<TestBlock>]
    public partial class TestDiagnostics
    {
    }
}

namespace VK.Blocks.Core
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class VKBlockDiagnosticsAttribute<TBlock> : Attribute
    {
    }
}
""";

        var generator = new VKBlockDiagnosticsGenerator();

        // Act
        var driver = GeneratorTestHelper.RunGenerator(source, generator);

        // Assert
        var runResult = driver.GetRunResult();
        Assert.Single(runResult.GeneratedTrees);
        return Verify(driver);
    }

    [Fact]
    public Task Verify_Internal_VKBlockDiagnostics_GeneratedCode()
    {
        // Arrange
        const string source = """
using System;
using VK.Blocks.Core;

namespace VK.Blocks.TestModule.Diagnostics
{
    internal sealed class InternalBlock
    {
        public const string BlockIdentifier = "VK.Blocks.InternalBlock";
        public const string BlockVersion = "1.0.0";
    }

    [VKBlockDiagnostics<InternalBlock>]
    internal partial class InternalDiagnostics
    {
    }
}

namespace VK.Blocks.Core
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class VKBlockDiagnosticsAttribute<TBlock> : Attribute
    {
    }
}
""";

        var generator = new VKBlockDiagnosticsGenerator();

        // Act
        var driver = GeneratorTestHelper.RunGenerator(source, generator);

        // Assert
        var runResult = driver.GetRunResult();
        Assert.Single(runResult.GeneratedTrees);
        return Verify(driver);
    }
}
