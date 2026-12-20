using System;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VK.Blocks.AI.Psyche;
using VK.Blocks.AI.Psyche.EFCore;
using VK.Blocks.Core;
using VK.Blocks.Persistence.EFCore;
using Xunit;

namespace VK.Blocks.AI.Psyche.IntegrationTests.Database;

/// <summary>
/// Integration tests verifying CS.05 soft delete compliance:
/// entities implementing IVKSoftDeletable (VKPsychePersonaEntity, VKPsycheDirectiveEntity, VKPsycheKnowledgeEntity)
/// are automatically excluded from queries when IsDeleted = true via EF Core global query filters.
/// Follows AP.01 (sealed class default), CS.01, CS.03, CS.05, and DL.01.
/// </summary>
public sealed class PsycheSoftDeleteIntegrationTests : VKUnitTestBase, IAsyncLifetime
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<PsycheSoftDeleteTestDbContext> _options;
    private readonly IVKGuidGenerator _guidGenerator = new VKFakeGuidGenerator();

    public PsycheSoftDeleteIntegrationTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _options = new DbContextOptionsBuilder<PsycheSoftDeleteTestDbContext>()
            .UseSqlite(_connection)
            .Options;
    }

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var context = new PsycheSoftDeleteTestDbContext(_options);
        await context.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Query_SoftDeletedDirectiveAndPersona_AreExcludedByGlobalFilter()
    {
        // [DL.01 / CS.05] Happy Path: Global soft delete query filter hides records where IsDeleted = true
        // Arrange
        var tenantId = VKTenantId.New(_guidGenerator);
        var activePersonaId = VKPersonaId.New(_guidGenerator);
        var deletedPersonaId = VKPersonaId.New(_guidGenerator);
        var activeDirectiveId = VKDirectiveId.New(_guidGenerator);
        var deletedDirectiveId = VKDirectiveId.New(_guidGenerator);
        var now = DateTimeOffset.UtcNow;

        await using (var seedContext = new PsycheSoftDeleteTestDbContext(_options))
        {
            seedContext.Personas.Add(new VKPsychePersonaEntity
            {
                TenantId = tenantId,
                Id = activePersonaId,
                Name = "ActiveArchitect",
                Description = "Active persona description",
                IsDeleted = false,
                CreatedAt = now
            });

            seedContext.Personas.Add(new VKPsychePersonaEntity
            {
                TenantId = tenantId,
                Id = deletedPersonaId,
                Name = "RetiredArchitect",
                Description = "Soft-deleted persona description",
                IsDeleted = true,
                CreatedAt = now
            });

            seedContext.Directives.Add(new VKPsycheDirectiveEntity
            {
                TenantId = tenantId,
                Id = activeDirectiveId,
                Overview = "Active Directive Charter",
                IsDeleted = false,
                CreatedAt = now
            });

            seedContext.Directives.Add(new VKPsycheDirectiveEntity
            {
                TenantId = tenantId,
                Id = deletedDirectiveId,
                Overview = "Deprecated Directive Charter",
                IsDeleted = true,
                CreatedAt = now
            });

            await seedContext.SaveChangesAsync();
        }

        // Act & Assert
        await using (var queryContext = new PsycheSoftDeleteTestDbContext(_options))
        {
            var personas = await queryContext.Personas.ToListAsync();
            personas.Should().ContainSingle(p => p.Id == activePersonaId);
            personas.Any(p => p.Id == deletedPersonaId).Should().BeFalse("Soft-deleted persona must be filtered out");

            var directives = await queryContext.Directives.ToListAsync();
            directives.Should().ContainSingle(d => d.Id == activeDirectiveId);
            directives.Any(d => d.Id == deletedDirectiveId).Should().BeFalse("Soft-deleted directive must be filtered out");

            // Verify with IgnoreQueryFilters: both active and soft-deleted entities exist physically
            var allPersonas = await queryContext.Personas.IgnoreQueryFilters().ToListAsync();
            allPersonas.Should().HaveCount(2);

            var allDirectives = await queryContext.Directives.IgnoreQueryFilters().ToListAsync();
            allDirectives.Should().HaveCount(2);
        }
    }

    [Fact]
    public async Task Query_SoftDeletedKnowledgeEntity_IsExcludedByGlobalFilter()
    {
        // [DL.01 / CS.05] Happy Path: Knowledge entity with IsDeleted = true is filtered out of standard queries
        // Arrange
        var tenantId = VKTenantId.New(_guidGenerator);
        var activeKnowledgeId = VKKnowledgeId.New(_guidGenerator);
        var deletedKnowledgeId = VKKnowledgeId.New(_guidGenerator);
        var now = DateTimeOffset.UtcNow;

        await using (var seedContext = new PsycheSoftDeleteTestDbContext(_options))
        {
            seedContext.Knowledges.Add(new VKPsycheKnowledgeEntity
            {
                TenantId = tenantId,
                Id = activeKnowledgeId,
                Content = "Active Knowledge: Valid security baseline.",
                IsDeleted = false,
                CreatedAt = now
            });

            seedContext.Knowledges.Add(new VKPsycheKnowledgeEntity
            {
                TenantId = tenantId,
                Id = deletedKnowledgeId,
                Content = "Deprecated Knowledge: Obsolete cipher suite.",
                IsDeleted = true,
                CreatedAt = now
            });

            await seedContext.SaveChangesAsync();
        }

        // Act & Assert
        await using (var queryContext = new PsycheSoftDeleteTestDbContext(_options))
        {
            var knowledges = await queryContext.Knowledges.ToListAsync();
            knowledges.Should().ContainSingle(k => k.Id == activeKnowledgeId);
            knowledges.Any(k => k.Id == deletedKnowledgeId).Should().BeFalse("Soft-deleted knowledge must be filtered out");

            var allKnowledges = await queryContext.Knowledges.IgnoreQueryFilters().ToListAsync();
            allKnowledges.Should().HaveCount(2);
        }
    }

    private sealed class PsycheSoftDeleteTestDbContext : VKBaseDbContext
    {
        private static readonly VKBlocksAIPsycheEFCoreModelContributor s_contributor = new();

        public PsycheSoftDeleteTestDbContext(DbContextOptions options)
            : base(options, null, null,
                creatingContributors: [s_contributor],
                conventionContributors: [s_contributor],
                filterContributors: [new SoftDeleteQueryFilterContributor()])
        {
        }

        protected override void ConfigureConventionsCustom(ModelConfigurationBuilder configurationBuilder)
        {
            base.ConfigureConventionsCustom(configurationBuilder);
            configurationBuilder.Properties<DateTimeOffset>().HaveConversion<Microsoft.EntityFrameworkCore.Storage.ValueConversion.DateTimeOffsetToBinaryConverter>();
            configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<Microsoft.EntityFrameworkCore.Storage.ValueConversion.DateTimeOffsetToBinaryConverter>();
        }

        public DbSet<VKPsycheDirectiveEntity> Directives => Set<VKPsycheDirectiveEntity>();
        public DbSet<VKPsychePersonaEntity> Personas => Set<VKPsychePersonaEntity>();
        public DbSet<VKPsycheKnowledgeEntity> Knowledges => Set<VKPsycheKnowledgeEntity>();
    }

    private sealed class SoftDeleteQueryFilterContributor : IVKGlobalFilterContributor
    {
        public void ApplyFilter(ModelBuilder modelBuilder, VKBaseDbContext context)
        {
            modelBuilder.Entity<VKPsycheDirectiveEntity>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<VKPsychePersonaEntity>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<VKPsycheKnowledgeEntity>().HasQueryFilter(e => !e.IsDeleted);
        }
    }
}
