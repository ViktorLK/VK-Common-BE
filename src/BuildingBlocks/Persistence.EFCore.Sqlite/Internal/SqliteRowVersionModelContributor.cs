using Microsoft.EntityFrameworkCore;
using VK.Blocks.Core;

namespace VK.Blocks.Persistence.EFCore.Sqlite.Internal;

/// <summary>
/// Model creating contributor for SQLite that assigns a SQLite-compatible default value
/// (<c>randomblob(8)</c>) to <see cref="IVKConcurrency.RowVersion"/> columns.
/// SQLite lacks native database-generated <c>rowversion</c> columns, so without a default
/// expression EF Core <c>INSERT ... RETURNING "RowVersion"</c> statements fail with a NOT NULL constraint error.
/// Follows AP.01 (sealed class default) and CS.08.
/// </summary>
internal sealed class SqliteRowVersionModelContributor : IVKModelCreatingContributor // [AP.01] [CS.08]
{
    /// <inheritdoc />
    public void ConfigureModel(ModelBuilder modelBuilder)
    {
        VKGuard.NotNull(modelBuilder);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(IVKConcurrency).IsAssignableFrom(entityType.ClrType))
            {
                modelBuilder.VKEntity(entityType.ClrType)
                    .Property(nameof(IVKConcurrency.RowVersion))
                    .HasDefaultValueSql("randomblob(8)");
            }
        }
    }
}
