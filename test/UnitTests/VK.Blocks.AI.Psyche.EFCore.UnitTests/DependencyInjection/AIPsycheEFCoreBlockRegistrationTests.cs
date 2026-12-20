using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Psyche.EFCore.Echo.Internal;
using VK.Blocks.Core;
using VK.Blocks.Persistence;
using VK.Blocks.Persistence.EFCore;

namespace VK.Blocks.AI.Psyche.EFCore.UnitTests.DependencyInjection;

/// <summary>
/// Dependency injection tests for <see cref="VKAIPsycheEFCoreBlock"/>.
/// Follows AP.01, AP.02, BB.02, and DL.01 rules.
/// </summary>
public sealed class AIPsycheEFCoreBlockRegistrationTests : VKUnitTestBase
{
    private static void RegisterPrerequisiteBlocks(IServiceCollection services)
    {
        services.AddVKBlockMarker<VKCoreBlock>();
        services.AddVKBlockMarker<VKAIBlock>();
        services.AddVKBlockMarker<VKAIPsycheBlock>();
        services.AddVKBlockMarker<VKPersistenceBlock>();
        services.AddVKBlockMarker<VKPersistenceEFCoreBlock>();
    }

    [Fact]
    // [DL.01] Method_Scenario_Expected naming convention
    public void AddVKAIPsycheEFCoreBlock_WhenPrerequisitesMissing_ThrowsVKDependencyException()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        // Act & Assert
        Assert.Throws<VKDependencyException>(() => services.AddVKAIPsycheEFCoreBlock(configuration));
    }

    [Fact]
    public void AddVKAIPsycheEFCoreBlock_WhenRegistered_MarksBlockAndRegistersServices()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        RegisterPrerequisiteBlocks(services);

        // Act
        services.AddVKAIPsycheEFCoreBlock(configuration);

        // Assert
        services.IsVKBlockRegistered<VKAIPsycheEFCoreBlock>().Should().BeTrue();

        // Verify IVKEchoStore is registered as EchoStore
        var echoStoreDescriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IVKEchoStore));
        echoStoreDescriptor.Should().NotBeNull();
        echoStoreDescriptor!.ImplementationType.Should().Be(typeof(EchoStore));
        echoStoreDescriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
    }

    [Fact]
    public void AddVKAIPsycheEFCoreBlock_WhenCalledTwice_IsIdempotent()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        RegisterPrerequisiteBlocks(services);

        // Act
        services.AddVKAIPsycheEFCoreBlock(configuration);
        services.AddVKAIPsycheEFCoreBlock(configuration);

        // Assert
        services.Where(d => d.ServiceType == typeof(IVKEchoStore)).Should().ContainSingle();
    }

    [Fact]
    public void AddVKAIPsycheEFCoreBlock_WhenDependenciesProvided_CanResolveEchoStore()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        RegisterPrerequisiteBlocks(services);

        services.AddVKAIPsycheEFCoreBlock(configuration);

        // Add stub/mock dependencies needed by EchoStore
        var mockDbContext = new Mock<DbContext>();
        var mockRepo = new Mock<IVKEntityRepository<VKPsycheEchoEntity>>();
        var mockUow = new Mock<IVKUnitOfWork>();
        var mockLogger = new Mock<ILogger<EchoStore>>();

        services.AddScoped(_ => mockDbContext.Object);
        services.AddScoped(_ => mockRepo.Object);
        services.AddScoped(_ => mockUow.Object);
        services.AddScoped(_ => mockLogger.Object);
        services.AddSingleton(TimeProvider.System);

        using var provider = services.BuildServiceProvider();

        // Act
        var echoStore = provider.GetService<IVKEchoStore>();

        // Assert
        echoStore.Should().NotBeNull();
        echoStore.Should().BeOfType<EchoStore>();
    }
}
