using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.Persist;

namespace VK.Tools.SourceGenerators.UnitTests.Persist;

public sealed class VKPersistRegistrationAnalyzerTests
{
    private const string StubHeader = """
using System;

namespace VK.Blocks.Core
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class VKPersistEntityAttribute : Attribute
    {
        public VKPersistEntityAttribute(Type domainType) => DomainType = domainType;
        public Type DomainType { get; }
    }
}
""";

    [Fact]
    public async Task Analyze_WhenNoPersistEntities_ReportsNoDiagnostics()
    {
        const string source = StubHeader + """
namespace VK.Blocks.Sample
{
    public sealed class PlainClass { }
}
""";

        var diagnostics = await GeneratorTestHelper.RunAnalyzerAsync(source, new VKPersistRegistrationAnalyzer());
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public async Task Analyze_WhenMissingBothRegistrations_ReportsVK2001AndVK2002()
    {
        const string source = StubHeader + """
using VK.Blocks.Core;

namespace VK.Blocks.Sample
{
    public sealed class Order { }

    [VKPersistEntity(typeof(Order))]
    public sealed class OrderEntity { }
}
""";

        var diagnostics = await GeneratorTestHelper.RunAnalyzerAsync(source, new VKPersistRegistrationAnalyzer());
        diagnostics.Should().Contain(d => d.Id == "VK2001" && d.Severity == DiagnosticSeverity.Error);
        diagnostics.Should().Contain(d => d.Id == "VK2002" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public async Task Analyze_WhenBothRegistrationsPresent_ReportsNoDiagnostics()
    {
        const string source = StubHeader + """
using VK.Blocks.Core;

namespace VK.Blocks.Sample
{
    public sealed class Order { }

    [VKPersistEntity(typeof(Order))]
    public sealed class OrderEntity { }

    public static class Registration
    {
        public static void Register()
        {
            AddGeneratedAggregateRepositories();
            AddGeneratedModelContributors();
        }

        private static void AddGeneratedAggregateRepositories() { }
        private static void AddGeneratedModelContributors() { }
    }
}
""";

        var diagnostics = await GeneratorTestHelper.RunAnalyzerAsync(source, new VKPersistRegistrationAnalyzer());
        diagnostics.Should().BeEmpty();
    }
}
