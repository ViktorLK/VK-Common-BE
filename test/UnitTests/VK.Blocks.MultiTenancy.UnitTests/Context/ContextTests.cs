using System;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.MultiTenancy.Context.Internal;
using Xunit;

namespace VK.Blocks.MultiTenancy.UnitTests.Context;

public sealed class ContextTests
{
    private static IVKAmbientContextAccessor CreateAmbientAccessor()
    {
        var services = new ServiceCollection();
        services.AddVKCoreBlock(new ConfigurationBuilder().Build());
        return services.BuildServiceProvider().GetRequiredService<IVKAmbientContextAccessor>();
    }

    [Fact]
    public void TenantContextAccessor_ShouldReturnTenant_InsideScope()
    {
        // Arrange
        var ambientAccessor = CreateAmbientAccessor();
        var accessor = new TenantContextAccessor();
        var tenantId = new VKTenantId(Guid.NewGuid());
        var tenant = VKTenantInfo.Create(tenantId, "Tenant 1");

        // Act & Assert
        accessor.IsResolved.Should().BeFalse();
        accessor.TenantName.Should().BeEmpty();

        using (ambientAccessor.BeginScope(tenant))
        {
            accessor.IsResolved.Should().BeTrue();
            accessor.TenantName.Should().Be("Tenant 1");
            accessor.TenantId.Should().Be(tenantId);
        }

        accessor.IsResolved.Should().BeFalse();
        accessor.TenantName.Should().BeEmpty();
    }

    [Fact]
    public void AmbientExtensions_BeginScope_ShouldThrow_WhenTenantIsNull()
    {
        // Arrange
        var ambientAccessor = CreateAmbientAccessor();

        // Act & Assert
        Action act = () => ambientAccessor.BeginScope((VKTenantInfo)null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TenantContextTenantProvider_ShouldReturnTenantIdFromContext()
    {
        // Arrange
        var ambientAccessor = CreateAmbientAccessor();
        var accessor = new TenantContextAccessor();
        var tenantId = new VKTenantId(Guid.NewGuid());
        var tenant = VKTenantInfo.Create(tenantId, "Tenant 1");
        var provider = new TenantContextTenantProvider(accessor);

        // Act & Assert
        using (ambientAccessor.BeginScope(tenant))
        {
            var result = provider.GetCurrentTenantId();
            result.Should().Be(tenantId);
        }
    }

    [Fact]
    public void TenantContextTenantProvider_ShouldReturnNull_WhenNoTenant()
    {
        // Arrange
        var accessor = new TenantContextAccessor();
        var provider = new TenantContextTenantProvider(accessor);

        // Act
        var result = provider.GetCurrentTenantId();

        // Assert
        result.Should().BeNull();
    }
}
