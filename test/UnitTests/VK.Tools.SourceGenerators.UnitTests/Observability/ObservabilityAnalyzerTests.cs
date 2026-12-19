using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.Observability;

namespace VK.Tools.SourceGenerators.UnitTests.Observability;

public sealed class ObservabilityAnalyzerTests
{
    private const string Stubs = """
using System;
using System.Diagnostics;

namespace VK.Test
{
    public interface IAuthorizationHandler { void Handle(); }

    public static class MetricsExt
    {
        public static void RecordEvaluation(this Stopwatch sw) { }
    }
}
""";

    [Fact]
    public async Task Analyze_HandlerMissingStopwatchAndMetrics_ReportsVK1001AndVK1002()
    {
        const string source = Stubs + """
namespace VK.Test
{
    public sealed class BadHandler : IAuthorizationHandler
    {
        public void Handle() { }
    }
}
""";

        var diagnostics = await GeneratorTestHelper.RunAnalyzerAsync(source, new ObservabilityAnalyzer());
        diagnostics.Should().Contain(d => d.Id == "VK1001" && d.Severity == DiagnosticSeverity.Warning);
        diagnostics.Should().Contain(d => d.Id == "VK1002" && d.Severity == DiagnosticSeverity.Warning);
    }

    [Fact]
    public async Task Analyze_HandlerWithStopwatchAndRecordEvaluation_ReportsNoDiagnostics()
    {
        const string source = Stubs + """
using System.Diagnostics;

namespace VK.Test
{
    public sealed class GoodHandler : IAuthorizationHandler
    {
        public void Handle()
        {
            var sw = Stopwatch.StartNew();
            sw.RecordEvaluation();
        }
    }
}
""";

        var diagnostics = await GeneratorTestHelper.RunAnalyzerAsync(source, new ObservabilityAnalyzer());
        diagnostics.Should().BeEmpty();
    }
}
