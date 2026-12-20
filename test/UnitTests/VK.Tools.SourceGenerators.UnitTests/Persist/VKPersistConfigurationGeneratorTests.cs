using System.Linq;
using FluentAssertions;
using VK.Tools.SourceGenerators.Persist;

namespace VK.Tools.SourceGenerators.UnitTests.Persist;

public sealed class VKPersistConfigurationGeneratorTests
{
    private const string EfCoreAndPersistStubs = """
using System;
using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;

namespace Microsoft.EntityFrameworkCore
{
    public interface IEntityTypeConfiguration<TEntity> where TEntity : class
    {
        void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> builder);
    }

    public static class RelationalEntityTypeBuilderExtensions
    {
        public static Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> ToTable<TEntity>(
            this Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> builder,
            string name,
            string? schema = null) where TEntity : class => builder;

        public static Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<TProperty> HasColumnName<TProperty>(
            this Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<TProperty> builder,
            string name) => builder;

        public static Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<TProperty> HasColumnType<TProperty>(
            this Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<TProperty> builder,
            string typeName) => builder;

        public static Microsoft.EntityFrameworkCore.Metadata.Builders.IndexBuilder<TEntity> HasDatabaseName<TEntity>(
            this Microsoft.EntityFrameworkCore.Metadata.Builders.IndexBuilder<TEntity> builder,
            string name) where TEntity : class => builder;
    }
}

namespace Microsoft.EntityFrameworkCore.Metadata.Builders
{
    public class KeyBuilder { }
    public class PropertyBuilder<TProperty>
    {
        public PropertyBuilder<TProperty> IsRequired(bool required = true) => this;
        public PropertyBuilder<TProperty> HasMaxLength(int maxLength) => this;
        public PropertyBuilder<TProperty> HasPrecision(int precision, int scale) => this;
        public PropertyBuilder<TProperty> IsConcurrencyToken(bool concurrencyToken = true) => this;
    }
    public class IndexBuilder<TEntity> where TEntity : class
    {
        public IndexBuilder<TEntity> IsUnique(bool unique = true) => this;
    }
    public class EntityTypeBuilder<TEntity> where TEntity : class
    {
        public KeyBuilder HasKey(Expression<Func<TEntity, object?>> keyExpression) => new();
        public PropertyBuilder<TProperty> Property<TProperty>(Expression<Func<TEntity, TProperty>> propertyExpression) => new();
        public IndexBuilder<TEntity> HasIndex(Expression<Func<TEntity, object?>> indexExpression) => new();
        public IndexBuilder<TEntity> HasIndex(params string[] propertyNames) => new();
        public EntityTypeBuilder<TEntity> Ignore(Expression<Func<TEntity, object?>> propertyExpression) => this;
        public EntityTypeBuilder<TEntity> Ignore(string propertyName) => this;
    }
}

namespace VK.Blocks.Core
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class VKPersistEntityAttribute : Attribute
    {
        public VKPersistEntityAttribute() { }
        public VKPersistEntityAttribute(string tableName) => TableName = tableName;
        public string? TableName { get; set; }
        public string? Schema { get; set; }
        public bool GenerateConfiguration { get; set; } = true;
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class VKPersistKeyAttribute : Attribute
    {
        public int Order { get; set; }
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class VKPersistColumnAttribute : Attribute
    {
        public string? Name { get; set; }
        public string? TypeName { get; set; }
        public int MaxLength { get; set; }
        public bool IsRequired { get; set; }
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class VKPersistIndexAttribute : Attribute
    {
        public string? Name { get; set; }
        public bool IsUnique { get; set; }
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class VKPersistIgnoreAttribute : Attribute { }
}
""";

    [Fact]
    public void Generate_EntityWithKeysColumnsIndexesAndIgnore_EmitsConfigurationAndCompilesCleanly()
    {
        const string source = EfCoreAndPersistStubs + """
namespace VK.Blocks.Sample
{
    using System;
    using System.ComponentModel.DataAnnotations;
    using VK.Blocks.Core;

    [VKPersistEntity(TableName = "orders", Schema = "sales")]
    public sealed class OrderEntity
    {
        [VKPersistKey(Order = 1)]
        public Guid TenantId { get; set; }

        [VKPersistKey(Order = 2)]
        public Guid Id { get; set; }

        [Required]
        [StringLength(64)]
        [VKPersistIndex(Name = "ix_orders_code", IsUnique = true)]
        public string Code { get; set; } = string.Empty;

        [VKPersistColumn(Name = "notes_text", TypeName = "text", MaxLength = 1024, IsRequired = false)]
        public string? Notes { get; set; }

        [VKPersistIgnore]
        public string TransientCache { get; set; } = string.Empty;
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKPersistConfigurationGenerator());

        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("IEntityTypeConfiguration<");
        generated.Should().Contain("ToTable(\"orders\", \"sales\")");
        generated.Should().Contain("HasKey(");
        generated.Should().Contain("HasMaxLength(64)");
        generated.Should().Contain("IsUnique()");
        generated.Should().Contain("Ignore(");
    }

    [Fact]
    public void Generate_WhenGenerateConfigurationIsFalse_EmitsNothing()
    {
        const string source = EfCoreAndPersistStubs + """
namespace VK.Blocks.Sample
{
    using System;
    using VK.Blocks.Core;

    [VKPersistEntity(GenerateConfiguration = false)]
    public sealed class SkippedEntity
    {
        [VKPersistKey]
        public Guid Id { get; set; }
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKPersistConfigurationGenerator());

        runResult.GeneratedTrees.Should().BeEmpty();
    }
}
