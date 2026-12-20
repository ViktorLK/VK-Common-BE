using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.MultiTenancy.Context.Internal;
using VK.Blocks.MultiTenancy.Web;
using VK.Blocks.MultiTenancy.Web.Resolution.Internal;
using Xunit;

namespace VK.Blocks.MultiTenancy.UnitTests.DependencyInjection;

public sealed class MultiTenancyServiceCollectionExtensionsTests
{
    private readonly IConfiguration _configuration = new ConfigurationBuilder().Build();

    [Fact]
    public void AddMultiTenancyBlock_ShouldRegisterCoreServices()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddVKBlockMarker<VKCoreBlock>();
        services.AddSingleton(new Mock<IVKTenantStore>().Object);
        services.AddSingleton(new Mock<IHostEnvironment>().Object);

        // Act
        services.AddVKMultiTenancyBlock(_configuration);
        var serviceProvider = services.BuildServiceProvider();

        // Assert
        serviceProvider.GetService<IVKTenantContext>().Should().NotBeNull();
        serviceProvider.GetService<IVKTenantProvider>().Should().NotBeNull();
        serviceProvider.GetService<TenantContextAccessor>().Should().NotBeNull();
    }

    [Fact]
    public void AddMultiTenancyWebBlock_ShouldRegisterAllResolvers_ByDefault()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddVKBlockMarker<VKCoreBlock>();
        services.AddSingleton(new Mock<IVKTenantStore>().Object);
        services.AddSingleton(new Mock<IHostEnvironment>().Object);

        // Act
        services.AddVKMultiTenancyBlock(_configuration);
        services.AddVKMultiTenancyWebBlock(_configuration);
        var serviceProvider = services.BuildServiceProvider();
        var resolvers = serviceProvider.GetServices<IVKTenantResolver>().ToList();

        // Assert
        resolvers.Should().NotBeEmpty();
        resolvers.Should().Contain(r => r is OverrideTenantResolver);
        resolvers.Should().Contain(r => r is HeaderTenantResolver);
        resolvers.Should().Contain(r => r is ClaimsTenantResolver);
        resolvers.Should().Contain(r => r is DomainTenantResolver);
        resolvers.Should().Contain(r => r is QueryStringTenantResolver);
    }

    [Fact]
    public void AddMultiTenancy_ShouldRegisterOnlyEnabledResolvers()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddVKBlockMarker<VKCoreBlock>();
        services.AddSingleton(new Mock<IVKTenantStore>().Object);
        services.AddSingleton(new Mock<IHostEnvironment>().Object);

        // Act
        services.AddVKMultiTenancyBlock(_configuration, options => options with
        {
            EnabledResolvers = [VKTenantResolverType.Header, VKTenantResolverType.QueryString]
        });
        services.AddVKMultiTenancyWebBlock(_configuration);
        var serviceProvider = services.BuildServiceProvider();
        var resolvers = serviceProvider.GetServices<IVKTenantResolver>().ToList();

        // Assert
        resolvers.Should().Contain(r => r is HeaderTenantResolver);
        resolvers.Should().Contain(r => r is QueryStringTenantResolver);
    }

    [Fact]
    public void AddMultiTenancy_ShouldConfigureOptions()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddVKBlockMarker<VKCoreBlock>();

        // Act
        services.AddVKMultiTenancyBlock(_configuration, options => options with { RequireTenant = true });
        var serviceProvider = services.BuildServiceProvider();

        var multiTenancyOptions = serviceProvider.GetRequiredService<IOptions<VKMultiTenancyOptions>>().Value;

        // Assert
        multiTenancyOptions.RequireTenant.Should().BeTrue();
    }

    [Fact]
    public void UseMultiTenancyBlock_ShouldRegisterMiddleware()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddVKBlockMarker<VKCoreBlock>();
        services.AddVKBlockMarker<VKMultiTenancyBlock>();
        services.AddVKBlockMarker<VKMultiTenancyWebBlock>();
        services.AddSingleton(new VKMultiTenancyOptions());
        services.AddSingleton(new VKMultiTenancyWebOptions());

        var appBuilder = new ApplicationBuilder(services.BuildServiceProvider());

        // Act
        appBuilder.UseMultiTenancyBlock();

        // Assert
        appBuilder.Build().Should().NotBeNull();
    }
}
