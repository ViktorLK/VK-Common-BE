using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Core;
using VK.Blocks.Persistence;
using VK.Blocks.Persistence.EFCore;
using Xunit;

namespace VK.Blocks.Persistence.EFCore.IntegrationTests.DependencyInjection;

/// <summary>
/// Unit tests for the dependency injection registration.
/// </summary>
public class DependencyInjectionTests
{
    /// <summary>
    /// Verifies that VKPersistenceEFCoreBlock correctly registers the necessary services when enabled.
    /// </summary>
    [Fact]
    public void AddVKPersistenceEFCoreBlock_RegistersServices()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        services.AddLogging();

        // Act
        services.AddVKCoreBlock(configuration);
        services.AddVKPersistenceBlock(configuration);
        services.AddVKPersistenceEFCoreBlock(configuration, options => options with
        {
            EnableAuditing = true,
            EnableSoftDelete = true
        });

        var provider = services.BuildServiceProvider();

        // Assert
        provider.GetService<VKAuditingInterceptor>().Should().NotBeNull();
        provider.GetService<VKSoftDeleteInterceptor>().Should().NotBeNull();
    }

    /// <summary>
    /// Verifies that VKPersistenceEFCoreBlock does not register interceptors when disabled in options.
    /// </summary>
    [Fact]
    public void AddVKPersistenceEFCoreBlock_OptionsDisabled_DoesNotRegisterInterceptors()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        services.AddLogging();

        // Act
        services.AddVKCoreBlock(configuration);
        services.AddVKPersistenceBlock(configuration);
        services.AddVKPersistenceEFCoreBlock(configuration, options => options with
        {
            EnableAuditing = false,
            EnableSoftDelete = false
        });

        var provider = services.BuildServiceProvider();

        // Assert
        provider.GetService<VKAuditingInterceptor>().Should().BeNull();
        provider.GetService<VKSoftDeleteInterceptor>().Should().BeNull();
    }
}







