using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Core;
using VK.Blocks.Persistence;
using VK.Blocks.Persistence.EFCore;
using Xunit;

namespace VK.Blocks.Persistence.EFCore.IntegrationTests.DependencyInjection;

/// <summary>
/// Unit tests for <see cref="VKPersistenceEFCoreBlockExtensions"/>.
/// </summary>
public class ServiceCollectionExtensionsTests
{
    private class TestDbContext : DbContext
    {
        public TestDbContext(DbContextOptions<TestDbContext> options) : base(options) { }
    }

    /// <summary>
    /// Verifies that AddVKDbContext registers the expected services.
    /// </summary>
    [Fact]
    public void AddVKDbContext_RegistersExpectedServices()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        // Act
        services.AddVKCoreBlock(configuration);
        services.AddVKPersistenceBlock(configuration);
        services.AddVKPersistenceEFCoreBlock(configuration, options => options with
        {
            EnableAuditing = true
        })
        .AddVKDatabase()
        .AddVKDbContext<TestDbContext>((dbBuilder, _) =>
        {
            dbBuilder.UseSqlite("DataSource=:memory:");
        });

        // Assert
        services.Should().Contain(sd => sd.ServiceType == typeof(IVKUnitOfWork) && sd.ImplementationType == typeof(VKUnitOfWork<TestDbContext>));
        services.Should().Contain(sd => sd.ServiceType == typeof(IVKEntityRepository<>) && sd.ImplementationType == typeof(VKEFCoreRepository<>));
        services.Should().Contain(sd => sd.ServiceType == typeof(IVKEntityReadRepository<>) && sd.ImplementationType == typeof(VKEFCoreReadRepository<>));
        services.Should().Contain(sd => sd.ServiceType == typeof(DbContext));
    }
}







