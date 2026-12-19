using System;
using System.Collections.Generic;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.DependencyInjection;

namespace VK.Tools.SourceGenerators.UnitTests.DependencyInjection;

public sealed class VKBlockMarkerGeneratorTests
{
    private const string ValidManualMarkerSource = """
using System;
using System.Collections.Generic;
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

public sealed partial class VKCustomBlock : IVKBlockMarker
{
    public string Identifier => "VK.Blocks.Custom";
    public string Version => "1.0.0";
    public IReadOnlyList<IVKBlockMarker> Dependencies => Array.Empty<IVKBlockMarker>();
    public string ActivitySourceName => "VK.Blocks.Custom";
    public string MeterName => "VK.Blocks.Custom";
}
""";

    [Fact]
    public void Generate_ManualPartialMarker_GeneratesInstanceAndNameAndCompilesCleanly()
    {
        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            ValidManualMarkerSource,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKBlockMarkerGenerator());

        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("IVKBlockMarkerProvider<VKCustomBlock>");
        generated.Should().Contain("public string Name => \"Custom\";");
    }

    [Fact]
    public void Generate_NonPartialMarker_ReportsVK001AndEmitsNothing()
    {
        const string source = """
using System;
using System.Collections.Generic;
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

public sealed class VKBrokenMarkerBlock : IVKBlockMarker
{
    public string Identifier => "VK.Blocks.Broken";
    public string Version => "1.0.0";
    public string Name => "Broken";
    public IReadOnlyList<IVKBlockMarker> Dependencies => Array.Empty<IVKBlockMarker>();
    public string ActivitySourceName => "VK.Blocks.Broken";
    public string MeterName => "VK.Blocks.Broken";
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKBlockMarkerGenerator(),
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences);

        runResult.Diagnostics.Should().ContainSingle(d => d.Id == "VK001" && d.Severity == DiagnosticSeverity.Error);
        runResult.GeneratedTrees.Should().BeEmpty();
    }

    [Fact]
    public void Generate_WhenDecoratedWithVKBlockMarkerAttribute_SkipsGeneration()
    {
        const string source = """
using System;
using System.Collections.Generic;
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKBlockMarker]
public sealed partial class VKAttrBlock : IVKBlockMarker
{
    public string Identifier => "VK.Blocks.Attr";
    public string Version => "1.0.0";
    public string Name => "Attr";
    public IReadOnlyList<IVKBlockMarker> Dependencies => Array.Empty<IVKBlockMarker>();
    public string ActivitySourceName => "VK.Blocks.Attr";
    public string MeterName => "VK.Blocks.Attr";
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKBlockMarkerGenerator(),
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences);

        runResult.Diagnostics.Should().BeEmpty();
        runResult.GeneratedTrees.Should().BeEmpty();
    }

    [Fact]
    public void Generate_ManualPartialMarker_IsIncrementallyCached()
    {
        GeneratorTestHelper.RunIncrementalAndAssertCached(
            ValidManualMarkerSource,
            new VKBlockMarkerGenerator(),
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences);
    }
}
