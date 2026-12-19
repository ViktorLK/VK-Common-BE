using Microsoft.EntityFrameworkCore;
using VK.Blocks.Persistence.EFCore;

namespace VK.Blocks.AI.Psyche.EFCore.UnitTests.Fixtures;

/// <summary>
/// Test DbContext configured with Psyche EFCore entities and SG-generated model/convention contributors.
/// Follows AP.01 (sealed class default).
/// </summary>
public sealed class TestPsycheDbContext : VKBaseDbContext
{
    private static readonly VKBlocksAIPsycheEFCoreModelContributor s_contributor = new();

    public TestPsycheDbContext(DbContextOptions<TestPsycheDbContext> options)
        : base(
            options,
            creatingContributors: [s_contributor],
            conventionContributors: [s_contributor])
    {
    }

    protected override void ConfigureConventionsCustom(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventionsCustom(configurationBuilder);
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<Microsoft.EntityFrameworkCore.Storage.ValueConversion.DateTimeOffsetToBinaryConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<Microsoft.EntityFrameworkCore.Storage.ValueConversion.DateTimeOffsetToBinaryConverter>();
    }

    public DbSet<VKPsycheEchoEntity> Echoes => Set<VKPsycheEchoEntity>();
    public DbSet<VKPsycheDirectiveEntity> Directives => Set<VKPsycheDirectiveEntity>();
    public DbSet<VKPsycheKnowledgeEntity> Knowledges => Set<VKPsycheKnowledgeEntity>();
    public DbSet<VKPsycheKnowledgeKeyEntity> KnowledgeKeys => Set<VKPsycheKnowledgeKeyEntity>();
    public DbSet<VKPsychePatternEntity> Patterns => Set<VKPsychePatternEntity>();
    public DbSet<VKPsychePersonaEntity> Personas => Set<VKPsychePersonaEntity>();
    public DbSet<VKPsycheProfileEntity> Profiles => Set<VKPsycheProfileEntity>();
    public DbSet<VKPsycheSessionEntity> Sessions => Set<VKPsycheSessionEntity>();
}
