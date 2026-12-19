using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.Domain;

namespace VK.Tools.SourceGenerators.UnitTests.Domain;

public sealed class VKEnumGovernanceAnalyzerTests
{
    [Fact]
    public async Task Analyze_EnumMissingUnderlyingTypeAndExplicitValues_ReportsVK1102AndVK1101()
    {
        const string source = """
namespace VK.Test
{
    public enum BadStatus
    {
        Pending,
        Active
    }
}
""";

        var diagnostics = await GeneratorTestHelper.RunAnalyzerAsync(source, new VKEnumGovernanceAnalyzer());
        diagnostics.Should().ContainSingle(d => d.Id == "VK1102" && d.Severity == DiagnosticSeverity.Warning);
        diagnostics.Count(d => d.Id == "VK1101" && d.Severity == DiagnosticSeverity.Warning).Should().Be(2);
    }

    [Fact]
    public async Task Analyze_CompliantEnum_ReportsNoDiagnostics()
    {
        const string source = """
namespace VK.Test
{
    public enum GoodStatus : byte
    {
        Pending = 0,
        Active = 1
    }
}
""";

        var diagnostics = await GeneratorTestHelper.RunAnalyzerAsync(source, new VKEnumGovernanceAnalyzer());
        diagnostics.Should().BeEmpty();
    }
}
