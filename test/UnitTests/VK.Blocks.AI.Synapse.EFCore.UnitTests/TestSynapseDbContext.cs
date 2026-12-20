using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using VK.Blocks.Persistence.EFCore;

namespace VK.Blocks.AI.Synapse.EFCore.UnitTests;

public sealed class TestSynapseDbContext : VKBaseDbContext
{
    private static readonly VKBlocksAISynapseEFCoreModelContributor s_contributor = new();

    public TestSynapseDbContext(DbContextOptions<TestSynapseDbContext> options)
        : base(
            options,
            creatingContributors: [s_contributor],
            conventionContributors: [s_contributor])
    {
    }

    protected override void ConfigureConventionsCustom(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventionsCustom(configurationBuilder);
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<DateTimeOffsetToBinaryConverter>();
    }

    public DbSet<VKAIConnectionEntity> Connections => Set<VKAIConnectionEntity>();
    public DbSet<VKAICostLedgerEntity> CostLedger => Set<VKAICostLedgerEntity>();
    public DbSet<VKAICumulativeQuotaEntity> CumulativeQuotas => Set<VKAICumulativeQuotaEntity>();
}
