using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy.Web;
using VK.Blocks.MultiTenancy.Web.Resolution.Internal;
using Xunit;

namespace VK.Blocks.MultiTenancy.UnitTests;

public sealed class QueryStringTenantResolverTests
{
    private readonly Mock<IHostEnvironment> _environmentMock;
    private readonly VKMultiTenancyWebOptions _options;

    public QueryStringTenantResolverTests()
    {
        _options = new VKMultiTenancyWebOptions
        {
            TenantQueryKey = "tid",
            TenantHeaderName = MultiTenancyResolutionConstants.HeaderName,
            TenantClaimType = MultiTenancyResolutionConstants.ClaimType,
            DomainTemplate = MultiTenancyResolutionConstants.DomainTemplate
        };

        _environmentMock = new Mock<IHostEnvironment>();
    }

    [Fact]
    public void Order_ShouldBe500()
    {
        // Arrange
        var resolver = new QueryStringTenantResolver(_options, _environmentMock.Object);

        // Assert
        resolver.Order.Should().Be(500);
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnSuccess_WhenQueryParameterExistsAndInDevelopment()
    {
        // Arrange
        _environmentMock.Setup(e => e.EnvironmentName).Returns(Environments.Development);
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString("?tid=tenant-1");
        var resolver = new QueryStringTenantResolver(_options, _environmentMock.Object);

        // Act
        var result = await resolver.ResolveAsync(context);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("tenant-1");
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnFailure_WhenNotInDevelopment()
    {
        // Arrange
        _environmentMock.Setup(e => e.EnvironmentName).Returns(Environments.Production);
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Test-Tenant"] = "";
        context.Request.QueryString = new QueryString("?tid=tenant-1");
        var resolver = new QueryStringTenantResolver(_options, _environmentMock.Object);

        // Act
        var result = await resolver.ResolveAsync(context);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.FirstError.Should().Be(VKMultiTenancyErrors.ResolverNotAllowed);
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnFailure_WhenParameterMissingInDevelopment()
    {
        // Arrange
        _environmentMock.Setup(e => e.EnvironmentName).Returns(Environments.Development);
        var context = new DefaultHttpContext();
        var resolver = new QueryStringTenantResolver(_options, _environmentMock.Object);

        // Act
        var result = await resolver.ResolveAsync(context);

        // Assert
        result.IsSkipped.Should().BeTrue();
        result.FirstError.Should().BeNull();
    }
}








