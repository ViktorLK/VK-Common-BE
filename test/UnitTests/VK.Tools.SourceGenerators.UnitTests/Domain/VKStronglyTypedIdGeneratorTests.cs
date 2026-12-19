using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.Domain;

namespace VK.Tools.SourceGenerators.UnitTests.Domain;

public sealed class VKStronglyTypedIdGeneratorTests
{
    private const string ValidIdSource = """
using System;
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKStronglyTypedId]
public readonly partial record struct OrderId;
""";

    [Fact]
    public void Generate_ValidPartialRecordStruct_CompilesCleanly()
    {
        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            ValidIdSource,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKStronglyTypedIdGenerator());

        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("OrderId");
        generated.Should().Contain("JsonConverter");
    }

    [Fact]
    public void Generate_NonPartialRecordStruct_ReportsVK001()
    {
        const string source = """
using System;
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKStronglyTypedId]
public readonly record struct BrokenId;
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKStronglyTypedIdGenerator(),
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences);

        runResult.Diagnostics.Should().ContainSingle(d => d.Id == "VK001" && d.Severity == DiagnosticSeverity.Error);
        runResult.GeneratedTrees.Should().BeEmpty();
    }

    [Fact]
    public void Generate_ValidPartialRecordStruct_IsIncrementallyCached()
    {
        GeneratorTestHelper.RunIncrementalAndAssertCached(
            ValidIdSource,
            new VKStronglyTypedIdGenerator(),
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences);
    }
}
