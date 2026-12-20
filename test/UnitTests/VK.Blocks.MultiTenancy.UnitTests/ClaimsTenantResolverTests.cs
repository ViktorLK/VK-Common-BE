using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.MultiTenancy.Web;
using VK.Blocks.MultiTenancy.Web.Resolution.Internal;
using Xunit;

namespace VK.Blocks.MultiTenancy.UnitTests;

public sealed class ClaimsTenantResolverTests
{
    private readonly VKMultiTenancyWebOptions _options;

    public ClaimsTenantResolverTests()
    {
        _options = new VKMultiTenancyWebOptions
        {
            TenantClaimType = "tenant_id",
            TenantHeaderName = MultiTenancyResolutionConstants.HeaderName,
            DomainTemplate = MultiTenancyResolutionConstants.DomainTemplate,
            TenantQueryKey = MultiTenancyResolutionConstants.QueryParameterName
        };
    }

    [Fact]
    public void Order_ShouldBe200()
    {
        // Arrange
        var resolver = new ClaimsTenantResolver(_options);

        // Assert
        resolver.Order.Should().Be(200);
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnSuccess_WhenClaimExists()
    {
        // Arrange
        var context = new DefaultHttpContext();
        var claims = new[] { new Claim("tenant_id", "tenant-1") };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        context.User = new ClaimsPrincipal(identity);
        var resolver = new ClaimsTenantResolver(_options);

        // Act
        var result = await resolver.ResolveAsync(context);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("tenant-1");
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnFailure_WhenUserNotAuthenticated()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity());
        var resolver = new ClaimsTenantResolver(_options);

        // Act
        var result = await resolver.ResolveAsync(context);

        // Assert
        result.IsSkipped.Should().BeTrue();
        result.FirstError.Should().BeNull();
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnFailure_WhenClaimMissing()
    {
        // Arrange
        var context = new DefaultHttpContext();
        var identity = new ClaimsIdentity(new[] { new Claim("other_claim", "value") }, "TestAuth");
        context.User = new ClaimsPrincipal(identity);
        var resolver = new ClaimsTenantResolver(_options);

        // Act
        var result = await resolver.ResolveAsync(context);

        // Assert
        result.IsSkipped.Should().BeTrue();
        result.FirstError.Should().BeNull();
    }
}








