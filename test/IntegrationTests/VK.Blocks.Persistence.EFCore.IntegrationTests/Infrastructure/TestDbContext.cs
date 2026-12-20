using VK.Blocks.Core;
using Microsoft.EntityFrameworkCore;
using VK.Blocks.Persistence.EFCore;

namespace VK.Blocks.Persistence.EFCore.Tests;

/// <summary>
/// A test <see cref="VKBaseDbContext"/> implementation for unit and integration tests.
/// </summary>
public class TestDbContext : VKBaseDbContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TestDbContext"/> class.
    /// </summary>
    /// <param name="options">The options to be used by a <see cref="DbContext"/>.</param>
    public TestDbContext(DbContextOptions<TestDbContext> options)
        : base(options, null, null,
            creatingContributors: [new Database.Internal.ConcurrencyModelContributor()],
            filterContributors: [new Database.Internal.SoftDeleteFilterContributor()])
    {
    }

    /// <summary>
    /// Gets or sets the products.
    /// </summary>
    public DbSet<TestProduct> Products { get; set; } = null!;

    /// <inheritdoc />
    protected override void OnModelCreatingCustom(ModelBuilder modelBuilder)
    {
        base.OnModelCreatingCustom(modelBuilder);

        modelBuilder.Entity<TestProduct>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Price).HasColumnType("decimal(18,2)");
        });
    }
}





