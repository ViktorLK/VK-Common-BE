using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.Observability;

namespace VK.Tools.SourceGenerators.UnitTests.Observability;

public sealed class EventIdConflictAnalyzerTests
{
    private const string LoggerStub = """
using System;

namespace Microsoft.Extensions.Logging
{
    public enum LogLevel { Information = 2 }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class LoggerMessageAttribute : Attribute
    {
        public LoggerMessageAttribute() { }
        public LoggerMessageAttribute(int eventId, LogLevel level, string message)
        {
            EventId = eventId;
        }
        public int EventId { get; set; }
    }
}
""";

    [Fact]
    public async Task Analyze_DuplicateEventIdAcrossMethods_ReportsVK1010()
    {
        const string source = LoggerStub + """
namespace VK.Test
{
    using Microsoft.Extensions.Logging;
    public static partial class LogA
    {
        [LoggerMessage(EventId = 4200)]
        public static void First() { }
    }

    public static partial class LogB
    {
        [LoggerMessage(4200, LogLevel.Information, "dup")]
        public static void Second() { }
    }
}
""";

        var diagnostics = await GeneratorTestHelper.RunAnalyzerAsync(source, new EventIdConflictAnalyzer());
        diagnostics.Should().ContainSingle(d => d.Id == "VK1010" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public async Task Analyze_UniqueEventIds_ReportsNoDiagnostics()
    {
        const string source = LoggerStub + """
namespace VK.Test
{
    using Microsoft.Extensions.Logging;
    public static partial class LogA
    {
        [LoggerMessage(EventId = 4201)]
        public static void First() { }

        [LoggerMessage(EventId = 4202)]
        public static void Second() { }
    }
}
""";

        var diagnostics = await GeneratorTestHelper.RunAnalyzerAsync(source, new EventIdConflictAnalyzer());
        diagnostics.Should().BeEmpty();
    }
}
