using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.Utilities;

namespace VK.Tools.SourceGenerators.UnitTests.Utilities;

public sealed class VKValueStringBuilderUsingAnalyzerTests
{
    private const string Stub = """
using System;

namespace VK.Blocks.Core
{
    public ref struct VKValueStringBuilder
    {
        public void Dispose() { }
    }
}
""";

    [Fact]
    public async Task Analyze_MissingUsingOnVKValueStringBuilder_ReportsVKCORE001()
    {
        const string source = Stub + """
using VK.Blocks.Core;

namespace VK.Test
{
    public static class Sample
    {
        public static void Run()
        {
            var sb = new VKValueStringBuilder();
            sb.Dispose();
        }
    }
}
""";

        var diagnostics = await GeneratorTestHelper.RunAnalyzerAsync(source, new VKValueStringBuilderUsingAnalyzer());
        diagnostics.Should().ContainSingle(d => d.Id == "VKCORE001" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public async Task Analyze_WithUsingDeclaration_ReportsNoDiagnostics()
    {
        const string source = Stub + """
using VK.Blocks.Core;

namespace VK.Test
{
    public static class Sample
    {
        public static void Run()
        {
            using var sb = new VKValueStringBuilder();
        }
    }
}
""";

        var diagnostics = await GeneratorTestHelper.RunAnalyzerAsync(source, new VKValueStringBuilderUsingAnalyzer());
        diagnostics.Should().BeEmpty();
    }
}
