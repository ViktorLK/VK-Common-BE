using System.Linq;
using FluentAssertions;
using VK.Tools.SourceGenerators.Persist;

namespace VK.Tools.SourceGenerators.UnitTests.Persist;

public sealed class VKPersistQueryAndSpecGeneratorTests
{
    private const string PersistQueryStubs = """
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

namespace VK.Blocks.Core
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class VKPersistEntityAttribute : Attribute
    {
        public bool GenerateQueriesAndSpecs { get; set; } = true;
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class VKPersistIndexAttribute : Attribute
    {
        public bool GenerateQuery { get; set; } = true;
        public bool IsUnique { get; set; }
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class VKPersistIgnoreAttribute : Attribute { }

    public interface IVKSoftDelete
    {
        bool IsDeleted { get; }
    }

    public static class VKGuard
    {
        public static T NotNull<T>(T value) => value;
    }
}

namespace VK.Blocks.Persistence
{
    public abstract class VKSpecification<T>(Expression<Func<T, bool>> criteria)
    {
        public Expression<Func<T, bool>> Criteria { get; } = criteria;
    }

    public interface IVKEntityReadRepository<TEntity>
    {
        Task<TEntity?> GetFirstOrDefaultAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
        Task<bool> AnyAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<TEntity>> GetListAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
        Task<int> CountAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
    }
}
""";

    [Fact]
    public void Generate_EntityWithIndexesSoftDeleteAndEnabled_EmitsQueriesAndSpecsAndCompilesCleanly()
    {
        const string source = PersistQueryStubs + """
namespace VK.Blocks.Sample
{
    using System;
    using VK.Blocks.Core;

    [VKPersistEntity]
    public sealed class ProductEntity : IVKSoftDelete
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }

        [VKPersistIndex(IsUnique = true)]
        public string Code { get; set; } = string.Empty;

        [VKPersistIndex(GenerateQuery = true, IsUnique = false)]
        public string Category { get; set; } = string.Empty;

        [VKPersistIndex(GenerateQuery = false)]
        public string InternalTag { get; set; } = string.Empty;

        public bool IsEnabled { get; set; }
        public bool IsDeleted { get; set; }
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: null,
            new VKPersistQueryAndSpecGenerator());

        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("GetByCodeAsync");
        generated.Should().Contain("ExistsByCodeAsync");
        generated.Should().NotContain("ListByCodeAsync"); // IsUnique = true
        generated.Should().Contain("ListByCategoryAsync");
        generated.Should().Contain("CountByCategoryAsync");
        generated.Should().Contain("ListByTenantIdAsync");
        generated.Should().NotContain("InternalTag");
        generated.Should().Contain("ActiveOnly()");
        generated.Should().Contain("NotDeleted()");
    }

    [Fact]
    public void Generate_WhenGenerateQueriesAndSpecsIsFalse_EmitsNothing()
    {
        const string source = PersistQueryStubs + """
namespace VK.Blocks.Sample
{
    using System;
    using VK.Blocks.Core;

    [VKPersistEntity(GenerateQueriesAndSpecs = false)]
    public sealed class NoQueryEntity
    {
        public Guid Id { get; set; }
        public string Code { get; set; } = string.Empty;
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: null,
            new VKPersistQueryAndSpecGenerator());

        runResult.GeneratedTrees.Should().BeEmpty();
    }
}
