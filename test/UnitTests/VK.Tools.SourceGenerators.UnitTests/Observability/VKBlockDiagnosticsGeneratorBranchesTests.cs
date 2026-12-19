using System.Linq;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.Observability;

namespace VK.Tools.SourceGenerators.UnitTests.Observability;

public sealed class VKBlockDiagnosticsGeneratorBranchesTests
{
    [Fact]
    public void Generate_BlockMarkerAndFeatureMarkerAndAppDiagnostics_AllCompileCleanly()
    {
        const string source = """
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKBlockMarker("Sample", Version = "1.2.3", Dependencies = [typeof(VKCoreBlock)])]
public sealed partial class VKSampleBlock;

[VKFeatureMarker("SubFeature", typeof(VKSampleBlock), Version = "1.2.3")]
public sealed partial class SampleSubFeature;

[VKAppDiagnostics("MyApp", Version = "3.0.0")]
public sealed partial class MyAppDiagnostics;
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKBlockDiagnosticsGenerator());

        runResult.GeneratedTrees.Should().HaveCount(3);
        var combined = string.Join("\n", runResult.GeneratedTrees.Select(static t => t.ToString()));
        combined.Should().Contain("VKSampleBlock");
        combined.Should().Contain("SampleSubFeature");
        combined.Should().Contain("MyAppDiagnostics");
    }

    [Fact]
    public void Generate_WhenAppDiagnosticsClassNotPartial_ReportsVK001()
    {
        const string source = """
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKAppDiagnostics("BrokenApp")]
public sealed class BrokenAppDiagnostics;
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKBlockDiagnosticsGenerator(),
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences);

        runResult.Diagnostics.Should().ContainSingle(d => d.Id == "VK001" && d.Severity == DiagnosticSeverity.Error);
    }
}
