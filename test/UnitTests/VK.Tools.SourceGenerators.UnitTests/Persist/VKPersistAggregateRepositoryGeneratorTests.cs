using System.Linq;
using FluentAssertions;
using VK.Tools.SourceGenerators.Persist;

namespace VK.Tools.SourceGenerators.UnitTests.Persist;

public sealed class VKPersistAggregateRepositoryGeneratorTests
{
    private const string AggregateStubs = """
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.EntityFrameworkCore
{
    public static class EntityFrameworkQueryableExtensions
    {
        public static IQueryable<TEntity> Include<TEntity, TProperty>(
            this IQueryable<TEntity> source,
            Expression<Func<TEntity, TProperty>> navigationPropertyPath) where TEntity : class => source;
    }
}

namespace VK.Blocks.Core
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class VKPersistEntityAttribute : Attribute
    {
        public VKPersistEntityAttribute(Type domainType) => DomainType = domainType;
        public Type DomainType { get; }
        public bool GenerateAggregateRepository { get; set; } = true;
        public string[] ProjectBy { get; set; } = Array.Empty<string>();
    }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class VKTraceAttribute(string name) : Attribute
    {
        public string Name { get; } = name;
    }

    public abstract class VKAggregateRoot<TId>
    {
        public TId Id { get; protected set; } = default!;
    }

    public readonly record struct SampleId(Guid Value)
    {
        public bool IsEmpty => Value == Guid.Empty;
    }

    public sealed record VKError(string Code, string Description);

    public sealed class VKResult
    {
        public bool IsSuccess { get; init; }
        public static VKResult Success() => new() { IsSuccess = true };
        public static VKResult Failure(VKError error) => new() { IsSuccess = false };
        public static VKResult<T> Success<T>(T value) => new() { IsSuccess = true, Value = value };
        public static VKResult<T> Failure<T>(VKError error) => new() { IsSuccess = false };
    }

    public sealed class VKResult<T>
    {
        public bool IsSuccess { get; init; }
        public T Value { get; init; } = default!;
    }

    public static class VKGuard
    {
        public static T NotNull<T>(T value) => value;
    }
}

namespace VK.Blocks.Persistence
{
    using VK.Blocks.Core;

    public static class VKPersistenceErrors
    {
        public static class Repository
        {
            public static readonly VKError EntityNotFound = new("Persist.NotFound", "Not found");
        }
        public static class Database
        {
            public static readonly VKError ExecutionFailed = new("Persist.ExecFailed", "Failed");
        }
    }

    public interface IVKUnitOfWork
    {
        Task<int> SaveChangesAsync(CancellationToken ct = default);
    }

    public interface IVKEntityRepository<TEntity> where TEntity : class
    {
        Task<TEntity?> GetFirstOrDefaultAsync(
            Expression<Func<TEntity, bool>> predicate,
            Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null,
            bool asNoTracking = true,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<TEntity>> GetListAsync(
            Expression<Func<TEntity, bool>>? predicate = null,
            Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null,
            bool asNoTracking = true,
            CancellationToken cancellationToken = default);

        Task<bool> AnyAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
        Task<int> CountAsync(Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default);
        Task AddAsync(TEntity entity, CancellationToken cancellationToken = default);
        Task AddRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);
        void Update(TEntity entity);
        void Delete(TEntity entity);
    }
}
""";

    [Fact]
    public void Generate_AggregateRootEntityWithProjectBy_EmitsRepositoryAndDIExtensions()
    {
        const string source = AggregateStubs + """
namespace VK.Blocks.Sample
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using VK.Blocks.Core;

    public sealed class OrderItem { }

    public sealed class Order : VKAggregateRoot<SampleId>
    {
        public string Number { get; set; } = string.Empty;
    }

    public interface IVKOrderRepository
    {
        Task<VKResult<Order>> FindByIdAsync(SampleId id, CancellationToken ct = default);
    }

    public sealed class OrderItemEntity { }

    [VKPersistEntity(typeof(Order), ProjectBy = new[] { "Items" })]
    public sealed class VKOrderEntity
    {
        public SampleId Id { get; set; }
        public string Number { get; set; } = string.Empty;
        public List<OrderItemEntity> Items { get; set; } = new();
    }

    public static class OrderMapper
    {
        public static Order ToDomain(this VKOrderEntity entity) => new() { Number = entity.Number };
        public static VKOrderEntity ToEntity(this Order domain) => new() { Id = domain.Id, Number = domain.Number };
        public static void MapOnto(this Order domain, VKOrderEntity tracked) => tracked.Number = domain.Number;
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKPersistAggregateRepositoryGenerator(),
            assemblyName: "VK.Blocks.Sample",
            extraReferences: null);

        runResult.Diagnostics.Should().NotContain(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
        var trees = runResult.GeneratedTrees.Select(static t => t.ToString()).ToList();

        var repoSource = trees.Should().ContainSingle(t => t.Contains("class OrderRepository")).Subject;
        repoSource.Should().Contain("FindByIdAsync");
        repoSource.Should().Contain("ListByIdsAsync");
        repoSource.Should().Contain("Include(e => e.Items)");
        repoSource.Should().Contain("db.order.find_by_id");

        var diSource = trees.Should().ContainSingle(t => t.Contains("AddGeneratedAggregateRepositories")).Subject;
        diSource.Should().Contain("OrderRepository");
    }

    [Fact]
    public void Generate_NonAggregateDomainType_DoesNotEmitRepository()
    {
        const string source = AggregateStubs + """
namespace VK.Blocks.Sample
{
    using System;
    using VK.Blocks.Core;

    public sealed class PlainModel
    {
        public Guid Id { get; set; }
    }

    [VKPersistEntity(typeof(PlainModel))]
    public sealed class PlainEntity
    {
        public Guid Id { get; set; }
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKPersistAggregateRepositoryGenerator(),
            assemblyName: "VK.Blocks.Sample");

        runResult.GeneratedTrees.Select(static t => t.ToString())
            .Should().NotContain(t => t.Contains("PlainRepository"));
    }

    [Fact]
    public void Generate_WhenGenerateAggregateRepositoryIsFalse_DoesNotEmitRepository()
    {
        const string source = AggregateStubs + """
namespace VK.Blocks.Sample
{
    using VK.Blocks.Core;

    public sealed class Order : VKAggregateRoot<SampleId> { }

    [VKPersistEntity(typeof(Order), GenerateAggregateRepository = false)]
    public sealed class VKOrderEntity
    {
        public SampleId Id { get; set; }
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKPersistAggregateRepositoryGenerator(),
            assemblyName: "VK.Blocks.Sample");

        runResult.GeneratedTrees.Select(static t => t.ToString())
            .Should().NotContain(t => t.Contains("OrderRepository"));
    }
}
