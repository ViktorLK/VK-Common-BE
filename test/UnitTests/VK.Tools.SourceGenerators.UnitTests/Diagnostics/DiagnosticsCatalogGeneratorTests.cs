using System.Linq;
using FluentAssertions;
using VK.Tools.SourceGenerators.Diagnostics;

namespace VK.Tools.SourceGenerators.UnitTests.Diagnostics;

public sealed class DiagnosticsCatalogGeneratorTests
{
    private const string Stubs = """
using System;
using Microsoft.Extensions.Logging;

namespace VK.Blocks.Core
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class VKMetricHistogramAttribute(string name) : Attribute
    {
        public string Name { get; } = name;
        public string? Unit { get; set; }
        public string? Description { get; set; }
    }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class VKMetricCounterAttribute(string name) : Attribute
    {
        public string Name { get; } = name;
        public string? Unit { get; set; }
        public string? Description { get; set; }
    }
}
""";

    [Fact]
    public void Generate_LoggerMessagesAndMetrics_EmitsObservabilityCatalogAndCompilesCleanly()
    {
        const string source = Stubs + """
namespace VK.Blocks.Sample
{
    using Microsoft.Extensions.Logging;
    using VK.Blocks.Core;

    internal static partial class SampleTelemetry
    {
        [LoggerMessage(EventId = 1001, Level = LogLevel.Information, Message = "Order {OrderId} created")]
        public static partial void LogOrderCreated(ILogger logger, string orderId);

        [VKMetricCounter("vk.sample.orders", Unit = "{order}", Description = "Created orders")]
        public static partial void CountOrder(long value);

        [VKMetricHistogram("vk.sample.order.latency", Unit = "ms", Description = "Order latency")]
        public static partial void RecordLatency(double ms);
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new DiagnosticsCatalogGenerator(),
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences);

        runResult.Diagnostics.Should().NotContain(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("VKObservabilityCatalog");
        generated.Should().Contain("1001");
        generated.Should().Contain("vk.sample.orders");
        generated.Should().Contain("vk.sample.order.latency");
    }
}
