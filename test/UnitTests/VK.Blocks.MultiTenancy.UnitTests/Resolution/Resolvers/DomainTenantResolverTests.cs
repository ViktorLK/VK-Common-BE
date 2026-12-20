using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.MultiTenancy.Web;
using VK.Blocks.MultiTenancy.Web.Resolution.Internal;
using Xunit;

namespace VK.Blocks.MultiTenancy.UnitTests.Resolution.Resolvers;

public sealed class DomainTenantResolverTests
{
    private readonly Mock<IVKTenantStore> _tenantStoreMock;
    private readonly VKMultiTenancyWebOptions _options;
    private readonly DomainTenantResolver _resolver;

    public DomainTenantResolverTests()
    {
        _tenantStoreMock = new Mock<IVKTenantStore>();
        _options = new VKMultiTenancyWebOptions
        {
            DomainTemplate = "{tenant}.vk.com",
            TenantHeaderName = MultiTenancyResolutionConstants.HeaderName,
            TenantClaimType = MultiTenancyResolutionConstants.ClaimType,
            TenantQueryKey = MultiTenancyResolutionConstants.QueryParameterName
        };

        _resolver = new DomainTenantResolver(_options, _tenantStoreMock.Object);
    }

    [Fact]
    public void Order_ShouldBe300()
    {
        // Assert
        _resolver.Order.Should().Be(300);
    }

    [Theory]
    [InlineData("tenant1.vk.com", "tenant1")]
    [InlineData("my-tenant.vk.com", "my-tenant")]
    public async Task ResolveAsync_ShouldReturnTenantId_WhenHostMatchesTemplate(string host, string expectedTenant)
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString(host);
        var tenantId = new VKTenantId(Guid.NewGuid());

        _tenantStoreMock.Setup(x => x.GetByDomainAsync(expectedTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(VKTenantInfo.Create(tenantId, expectedTenant)));

        // Act
        var result = await _resolver.ResolveAsync(context);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(tenantId.ToString());
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnSkipped_WhenHostDoesNotMatchSuffix()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("tenant1.other.com");

        // Act
        var result = await _resolver.ResolveAsync(context);

        // Assert
        result.IsSkipped.Should().BeTrue();
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnSkipped_WhenHostIsEmpty()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("");

        // Act
        var result = await _resolver.ResolveAsync(context);

        // Assert
        result.IsSkipped.Should().BeTrue();
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnFailure_WhenTenantNotFoundInStore()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("unknown.vk.com");

        _tenantStoreMock.Setup(x => x.GetByDomainAsync("unknown", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKTenantInfo>(VKMultiTenancyErrors.TenantNotFound));

        // Act
        var result = await _resolver.ResolveAsync(context);

        // Assert
        result.IsFailed.Should().BeTrue();
        result.FirstError.Should().Be(VKMultiTenancyErrors.TenantNotFound);
    }

    [Fact]
    public async Task ResolveAsync_ShouldHandlePrefixInTemplate()
    {
        // Arrange
        var localOptions = new VKMultiTenancyWebOptions
        {
            DomainTemplate = "app-{tenant}.vk.com",
            TenantHeaderName = MultiTenancyResolutionConstants.HeaderName,
            TenantClaimType = MultiTenancyResolutionConstants.ClaimType,
            TenantQueryKey = MultiTenancyResolutionConstants.QueryParameterName
        };
        var resolver = new DomainTenantResolver(localOptions, _tenantStoreMock.Object);

        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("app-tenant1.vk.com");
        var tenantId = new VKTenantId(Guid.NewGuid());

        _tenantStoreMock.Setup(x => x.GetByDomainAsync("tenant1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(VKTenantInfo.Create(tenantId, "tenant1")));

        // Act
        var result = await resolver.ResolveAsync(context);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(tenantId.ToString());
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnSkipped_WhenTemplateHasNoPlaceholder()
    {
        // Arrange
        var localOptions = _options with { DomainTemplate = "static.vk.com" };
        var resolver = new DomainTenantResolver(localOptions, _tenantStoreMock.Object);

        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("static.vk.com");

        // Act
        var result = await resolver.ResolveAsync(context);

        // Assert
        result.IsSkipped.Should().BeTrue();
    }
}
