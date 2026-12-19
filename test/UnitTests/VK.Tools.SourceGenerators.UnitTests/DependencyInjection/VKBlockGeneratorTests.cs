using System.Linq;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.DependencyInjection;
using VK.Tools.SourceGenerators.Observability;

namespace VK.Tools.SourceGenerators.UnitTests.DependencyInjection;

public sealed class VKBlockGeneratorTests
{
    [Fact]
    public void Generate_DefaultToggleableFalse_DoesNotGenerateEnabledAndCompilesCleanly()
    {
        const string source = """
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKBlockMarker(Dependencies = [typeof(VKCoreBlock)])]
public sealed partial class VKSampleBlock;

public sealed partial record VKSampleOptions : IVKBlockOptions
{
    public string Endpoint { get; init; } = "https://example.com";
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKBlockDiagnosticsGenerator(),
            new VKBlockGenerator());

        var generatedTexts = runResult.GeneratedTrees.Select(static t => t.ToString()).ToList();
        var optionsSource = generatedTexts.Should().ContainSingle(t => t.Contains("partial record VKSampleOptions")).Subject;
        optionsSource.Should().NotContain("IVKToggleableBlockOptions");
        optionsSource.Should().NotContain("bool Enabled");

        var registrationSource = generatedTexts.Should().ContainSingle(t => t.Contains("class SampleBlockRegistration")).Subject;
        registrationSource.Should().NotContain("if (!options.Enabled)");
    }

    [Fact]
    public void Generate_ExplicitToggleableTrue_WithoutManualEnabled_GeneratesToggleableMembersAndCompilesCleanly()
    {
        const string source = """
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKBlockMarker(Dependencies = [typeof(VKCoreBlock)], Toggleable = true)]
public sealed partial class VKSampleBlock;

public sealed partial record VKSampleOptions : IVKBlockOptions
{
    public string Endpoint { get; init; } = "https://example.com";
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKBlockDiagnosticsGenerator(),
            new VKBlockGenerator());

        var generatedTexts = runResult.GeneratedTrees.Select(static t => t.ToString()).ToList();
        var optionsSource = generatedTexts.Should().ContainSingle(t => t.Contains("partial record VKSampleOptions")).Subject;
        optionsSource.Should().Contain("IVKToggleableBlockOptions");
        optionsSource.Should().Contain("public bool Enabled { get; init; } = true;");
    }

    [Fact]
    public void Generate_ExplicitToggleableTrue_WithManualEnabled_DoesNotDuplicateEnabledPropertyAndCompilesCleanly()
    {
        const string source = """
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKBlockMarker(Dependencies = [typeof(VKCoreBlock)], Toggleable = true)]
public sealed partial class VKSampleBlock;

public sealed partial record VKSampleOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = false;
    public string Endpoint { get; init; } = "https://example.com";
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKBlockDiagnosticsGenerator(),
            new VKBlockGenerator());

        var generatedTexts = runResult.GeneratedTrees.Select(static t => t.ToString()).ToList();
        var optionsSource = generatedTexts.Should().ContainSingle(t => t.Contains("partial record VKSampleOptions")).Subject;
        optionsSource.Should().NotContain("public bool Enabled");
    }

    [Fact]
    public void Generate_WhenBlockIsNotPartial_ReportsVK001AndEmitsNothing()
    {
        const string source = """
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKBlockMarker]
public sealed class VKBrokenBlock;
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKBlockGenerator(),
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences);

        runResult.Diagnostics.Should().ContainSingle(d => d.Id == "VK001" && d.Severity == DiagnosticSeverity.Error);
        runResult.GeneratedTrees.Should().BeEmpty();
    }

    [Fact]
    public void Generate_WhenCoreBlock_SkipsGeneration()
    {
        const string source = """
using VK.Blocks.Core;

namespace VK.Blocks.CoreTest;

[VKBlockMarker]
public sealed partial class VKCoreBlock;
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKBlockGenerator(),
            assemblyName: "VK.Blocks.CoreTest",
            extraReferences: GeneratorTestHelper.CoreReferences);

        runResult.Diagnostics.Should().BeEmpty();
        runResult.GeneratedTrees.Should().BeEmpty();
    }
}
