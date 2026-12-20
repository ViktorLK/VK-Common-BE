using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.Persistence.EFCore.IntegrationTests.Extensions;

public class BaseDbContextExtensionsTests
{
    private class TestSoftDeleteEntity : IVKSoftDeletable
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
        public DateTimeOffset? DeletedAt { get; set; }
        public VKUserId? DeletedBy { get; set; }
    }

    private class TestDbContext : VKBaseDbContext
    {
        public TestDbContext(DbContextOptions options, VKPersistenceEFCoreOptions? persistenceOptions = null)
            : base(options, null, persistenceOptions,
                creatingContributors: [new Database.Internal.ConcurrencyModelContributor()],
                filterContributors: [new Database.Internal.SoftDeleteFilterContributor()]) { }

        public DbSet<TestSoftDeleteEntity> SoftDeleteEntities { get; set; } = null!;
    }

    private static DbContextOptions<TestDbContext> CreateOptions()
    {
        var connection = new Microsoft.Data.Sqlite.SqliteConnection("DataSource=:memory:");
        connection.Open();
        return new DbContextOptionsBuilder<TestDbContext>()
            .UseSqlite(connection)
            .Options;
    }

    [Fact]
    public void ApplyGlobalFilters_SoftDelete_FiltersDeletedEntities()
    {
        // Arrange
        var options = CreateOptions();

        using (var context = new TestDbContext(options))
        {
            context.Database.EnsureCreated();
            context.SoftDeleteEntities.AddRange(
                new TestSoftDeleteEntity { Id = 1, IsDeleted = false },
                new TestSoftDeleteEntity { Id = 2, IsDeleted = true }
            );
            context.SaveChanges();
        }

        // Act & Assert
        using (var context = new TestDbContext(options))
        {
            var results = context.SoftDeleteEntities.ToList();
            results.Should().HaveCount(1);
            results[0].Id.Should().Be(1);
        }
    }
}





