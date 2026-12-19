using System.Linq;
using FluentAssertions;
using VK.Tools.SourceGenerators.Persist;

namespace VK.Tools.SourceGenerators.UnitTests.Persist;

public sealed class VKPersistConventionGeneratorTests
{
    private const string ConventionStubs = """
using System;
using System.Linq.Expressions;
using System.Reflection;

namespace Microsoft.EntityFrameworkCore
{
    public class ModelBuilder
    {
        public ModelBuilder ApplyConfigurationsFromAssembly(Assembly assembly) => this;
    }

    public class PropertiesConfigurationBuilder<TProperty>
    {
        public PropertiesConfigurationBuilder<TProperty> HaveConversion<TConversion>() => this;
    }

    public class ModelConfigurationBuilder
    {
        public PropertiesConfigurationBuilder<TProperty> Properties<TProperty>() => new();
    }
}

namespace Microsoft.EntityFrameworkCore.Storage.ValueConversion
{
    public abstract class ValueConverter<TModel, TProvider>(
        Expression<Func<TModel, TProvider>> convertToProviderExpression,
        Expression<Func<TProvider, TModel>> convertFromProviderExpression)
    {
    }
}

namespace VK.Blocks.Core
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class VKPersistEntityAttribute : Attribute { }

    public interface IVKStronglyTypedId<TValue>
    {
        TValue Value { get; }
    }

    public static class VKGuard
    {
        public static T NotNull<T>(T value) => value;
    }
}

namespace VK.Blocks.Persistence.EFCore
{
    using Microsoft.EntityFrameworkCore;
    public interface IVKModelCreatingContributor
    {
        void ConfigureModel(ModelBuilder modelBuilder);
    }

    public interface IVKModelConventionContributor
    {
        void ConfigureConventions(ModelConfigurationBuilder configurationBuilder);
    }
}
""";

    [Fact]
    public void Generate_EntityWithStronglyTypedId_EmitsModelContributorAndConverterAndCompilesCleanly()
    {
        const string source = ConventionStubs + """
namespace VK.Blocks.Sample
{
    using System;
    using VK.Blocks.Core;

    public readonly record struct OrderId(Guid Value) : IVKStronglyTypedId<Guid>;

    [VKPersistEntity]
    public sealed class OrderEntity
    {
        public OrderId Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKPersistConventionGenerator());

        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("VKBlocksSampleModelContributor");
        generated.Should().Contain("OrderIdAutoEfCoreConverter");
        generated.Should().Contain("HaveConversion<OrderIdAutoEfCoreConverter>()");
        generated.Should().Contain("AddGeneratedModelContributors");
    }

    [Fact]
    public void Generate_AssemblyWithoutPersistEntities_EmitsNothing()
    {
        const string source = ConventionStubs + """
namespace VK.Blocks.Sample
{
    public sealed class PlainDto
    {
        public string Name { get; set; } = string.Empty;
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKPersistConventionGenerator());

        runResult.GeneratedTrees.Should().BeEmpty();
    }
}
