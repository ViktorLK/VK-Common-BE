using System.Linq;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.DependencyInjection;
using VK.Tools.SourceGenerators.Observability;

namespace VK.Tools.SourceGenerators.UnitTests.DependencyInjection;

public sealed class VKFeatureGeneratorTests
{
    [Fact]
    public void Generate_WhenParentBlockNotToggleable_DoesNotReferenceParentEnabledAndCompilesCleanly()
    {
        const string source = """
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKBlockMarker(Dependencies = [typeof(VKCoreBlock)])]
public sealed partial class VKSampleBlock;

public sealed partial record VKSampleOptions : IVKBlockOptions;

[VKFeature(typeof(VKSampleBlock), OptionsType = typeof(VKAlphaOptions))]
internal sealed partial class AlphaFeature;

public sealed partial record VKAlphaOptions : IVKBlockOptions
{
    public bool Enabled { get; init; } = true;
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKBlockDiagnosticsGenerator(),
            new VKBlockGenerator(),
            new VKFeatureGenerator());

        var featureSource = runResult.GeneratedTrees
            .Select(static t => t.ToString())
            .Should().ContainSingle(t => t.Contains("partial class AlphaFeature")).Subject;

        featureSource.Should().NotContain("parentOptions.Enabled");
    }

    [Fact]
    public void Generate_WhenParentBlockToggleableTrue_ChecksParentEnabledAndCompilesCleanly()
    {
        const string source = """
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKBlockMarker(Dependencies = [typeof(VKCoreBlock)], Toggleable = true)]
public sealed partial class VKSampleBlock;

public sealed partial record VKSampleOptions : IVKBlockOptions;

[VKFeature(typeof(VKSampleBlock), OptionsType = typeof(VKBetaOptions))]
internal sealed partial class BetaFeature;

public sealed partial record VKBetaOptions : IVKBlockOptions
{
    public bool Enabled { get; init; } = true;
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKBlockDiagnosticsGenerator(),
            new VKBlockGenerator(),
            new VKFeatureGenerator());

        var featureSource = runResult.GeneratedTrees
            .Select(static t => t.ToString())
            .Should().ContainSingle(t => t.Contains("partial class BetaFeature")).Subject;

        featureSource.Should().Contain("parentOptions.Enabled");
    }

    [Fact]
    public void Generate_WhenFeatureOptionsIsNotPartial_ReportsVK001()
    {
        const string source = """
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKBlockMarker]
public sealed partial class VKSampleBlock;

[VKFeature(typeof(VKSampleBlock), OptionsType = typeof(VKBrokenOptions))]
internal sealed partial class BrokenFeature;

public sealed record VKBrokenOptions : IVKBlockOptions
{
    public bool Enabled { get; init; } = true;
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKFeatureGenerator(),
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences);

        runResult.Diagnostics.Should().ContainSingle(d => d.Id == "VK001" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Generate_WithImplicitArgsMode_EmitsArgsAndOptionsProviderAndCompilesCleanly()
    {
        const string source = """
using System;
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKBlockMarker(Dependencies = [typeof(VKCoreBlock)])]
public sealed partial class VKSampleBlock;

public sealed partial record VKSampleOptions : IVKBlockOptions;

[VKFeature(
    typeof(VKSampleBlock),
    OptionsType = typeof(VKSearchOptions),
    ArgsGenerationMode = VKArgsGenerationMode.Implicit)]
internal sealed partial class SearchFeature;

public sealed partial record VKSearchOptions : IVKBlockOptions
{
    public bool Enabled { get; init; } = true;
    public int MaxResults { get; init; } = 20;
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(5);
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKBlockDiagnosticsGenerator(),
            new VKBlockGenerator(),
            new VKFeatureGenerator());

        var trees = runResult.GeneratedTrees.Select(static t => t.ToString()).ToList();

        var argsSource = trees.Should().ContainSingle(t => t.Contains("public partial record VKSearchArgs")).Subject;
        argsSource.Should().Contain("public global::System.Int32? MaxResults { get; init; }");
        argsSource.Should().Contain("public static VKSearchOptions Merge(this VKSearchArgs? args, VKSearchOptions options)");

        var providerSource = trees.Should().ContainSingle(t => t.Contains("public interface IVKSearchOptionsProvider")).Subject;
        providerSource.Should().Contain("DefaultSearchOptionsProvider");
        providerSource.Should().Contain("args.Merge(_options)");
    }

    [Fact]
    public void Generate_WithVKOptionsOverrideAndArgsBaseType_EmitsBasePropertiesAndCompilesCleanly()
    {
        const string source = """
using System;
using System.Collections.Generic;
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

public interface IVKCustomArgsBase
{
    TimeSpan? Timeout { get; init; }
    IDictionary<string, object> Context { get; init; }
}

[VKBlockMarker(Dependencies = [typeof(VKCoreBlock)])]
public sealed partial class VKSampleBlock;

public sealed partial record VKSampleOptions : IVKBlockOptions;

[VKFeature(
    typeof(VKSampleBlock),
    OptionsType = typeof(VKQueryOptions),
    ArgsBaseType = typeof(IVKCustomArgsBase))]
internal sealed partial class QueryFeature;

[VKOptions(ArgsMode = VKArgsGenerationMode.Implicit)]
public sealed partial record VKQueryOptions : IVKBlockOptions
{
    public bool Enabled { get; init; } = true;
    public int TopK { get; init; } = 10;
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKBlockDiagnosticsGenerator(),
            new VKBlockGenerator(),
            new VKFeatureGenerator());

        var argsSource = runResult.GeneratedTrees
            .Select(static t => t.ToString())
            .Should().ContainSingle(t => t.Contains("public partial record VKQueryArgs")).Subject;

        argsSource.Should().Contain("IVKCustomArgsBase, IVKArgs<VKQueryArgs>");
        argsSource.Should().Contain("Context { get; init; } = new System.Collections.Generic.Dictionary<string, object>();");
        argsSource.Should().Contain("Timeout = args.Timeout ?? options.Timeout");
        argsSource.Should().Contain("TopK = args.TopK ?? options.TopK");
    }

    [Fact]
    public void Generate_UnrelatedSyntaxTreeEdit_RemainsCached()
    {
        const string source = """
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKBlockMarker(Dependencies = [typeof(VKCoreBlock)])]
public sealed partial class VKSampleBlock;

public sealed partial record VKSampleOptions : IVKBlockOptions;

[VKFeature(
    typeof(VKSampleBlock),
    OptionsType = typeof(VKCacheFeatureOptions),
    ArgsGenerationMode = VKArgsGenerationMode.Implicit)]
internal sealed partial class CacheFeature;

public sealed partial record VKCacheFeatureOptions : IVKBlockOptions
{
    public bool Enabled { get; init; } = true;
    public int MaxItems { get; init; } = 100;
}
""";

        GeneratorTestHelper.RunIncrementalAndAssertCached(
            source,
            new VKFeatureGenerator(),
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences);
    }
}
