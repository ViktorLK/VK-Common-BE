using System.Linq;
using FluentAssertions;
using VK.Tools.SourceGenerators.Observability;

namespace VK.Tools.SourceGenerators.UnitTests.Observability;

public sealed class VKMetricDiagnosticsGeneratorTests
{
    private const string MetricStubs = """
using System;
using System.Diagnostics.Metrics;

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

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class VKMetricUpDownCounterAttribute(string name) : Attribute
    {
        public string Name { get; } = name;
        public string? Unit { get; set; }
        public string? Description { get; set; }
    }

    [AttributeUsage(AttributeTargets.Parameter)]
    public sealed class VKMetricTagAttribute(string key) : Attribute
    {
        public string Key { get; } = key;
    }
}
""";

    [Fact]
    public void Generate_HistogramCounterAndUpDownCounter_EmitsInstrumentsAndCompilesCleanly()
    {
        const string source = MetricStubs + """
namespace VK.Blocks.Sample
{
    using System.Diagnostics.Metrics;
    using VK.Blocks.Core;

    internal static partial class SampleDiagnostics
    {
        public static readonly Meter Meter = new("VK.Blocks.Sample", "1.0.0");

        [VKMetricHistogram("vk.sample.duration", Unit = "ms", Description = "Request duration")]
        public static partial void RecordDuration(
            double durationMs,
            [VKMetricTag("http.route")] string route,
            string status);

        [VKMetricCounter("vk.sample.requests", Unit = "{request}", Description = "Total requests")]
        public static partial void IncrementRequests(
            [VKMetricTag("tenant.id")] string tenantId);

        [VKMetricUpDownCounter("vk.sample.active", Unit = "{connection}", Description = "Active connections")]
        public static partial void AdjustActive(int delta);
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKMetricDiagnosticsGenerator());

        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("CreateHistogram");
        generated.Should().Contain("CreateCounter");
        generated.Should().Contain("CreateUpDownCounter");
        generated.Should().Contain("vk.sample.duration");
        generated.Should().Contain("http.route");
        generated.Should().Contain("vk.sample.requests");
        generated.Should().Contain("vk.sample.active");
    }
}
