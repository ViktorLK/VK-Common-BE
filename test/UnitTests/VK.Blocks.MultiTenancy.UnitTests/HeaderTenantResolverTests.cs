using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.MultiTenancy.Web;
using VK.Blocks.MultiTenancy.Web.Resolution.Internal;
using Xunit;

namespace VK.Blocks.MultiTenancy.UnitTests;

public sealed class HeaderTenantResolverTests
{
    private readonly VKMultiTenancyWebOptions _options;
    private readonly Mock<IVKTenantStore> _tenantStoreMock;

    public HeaderTenantResolverTests()
    {
        _tenantStoreMock = new Mock<IVKTenantStore>();
        _options = new VKMultiTenancyWebOptions
        {
            TenantHeaderName = "X-Test-Tenant",
            TenantClaimType = MultiTenancyResolutionConstants.ClaimType,
            DomainTemplate = MultiTenancyResolutionConstants.DomainTemplate,
            TenantQueryKey = MultiTenancyResolutionConstants.QueryParameterName
        };
    }

    [Fact]
    public void Order_ShouldBe100()
    {
        // Arrange
        var resolver = new HeaderTenantResolver(_tenantStoreMock.Object, _options);

        // Assert
        resolver.Order.Should().Be(100);
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnSuccess_WhenHeaderExists()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Test-Tenant"] = "tenant-1";
        var resolver = new HeaderTenantResolver(_tenantStoreMock.Object, _options);

        // Act
        var result = await resolver.ResolveAsync(context);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("tenant-1");
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnFailure_WhenHeaderMissing()
    {
        // Arrange
        var context = new DefaultHttpContext();
        var resolver = new HeaderTenantResolver(_tenantStoreMock.Object, _options);

        // Act
        var result = await resolver.ResolveAsync(context);

        // Assert
        result.IsSkipped.Should().BeTrue();
        result.FirstError.Should().BeNull();
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnFailure_WhenHeaderEmpty()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Test-Tenant"] = "";
        var resolver = new HeaderTenantResolver(_tenantStoreMock.Object, _options);

        // Act
        var result = await resolver.ResolveAsync(context);

        // Assert
        result.IsSkipped.Should().BeTrue();
        result.FirstError.Should().BeNull();
    }
}








