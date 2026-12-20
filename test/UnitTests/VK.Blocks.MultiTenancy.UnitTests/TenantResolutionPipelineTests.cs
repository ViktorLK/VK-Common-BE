using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.MultiTenancy.Web;
using VK.Blocks.MultiTenancy.Web.Resolution.Internal;
using Xunit;

namespace VK.Blocks.MultiTenancy.UnitTests;

public sealed class TenantResolutionPipelineTests
{
    private readonly Mock<ILogger<TenantResolutionPipeline>> _loggerMock;

    public TenantResolutionPipelineTests()
    {
        _loggerMock = new Mock<ILogger<TenantResolutionPipeline>>();
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnFirstSuccess_WhenMultipleResolversExist()
    {
        // Arrange
        var context = new DefaultHttpContext();
        var resolver1 = new Mock<IVKTenantResolver>();
        resolver1.Setup(r => r.Order).Returns(200);
        resolver1.Setup(r => r.ResolveAsync(context, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success("tenant-2"));

        var resolver2 = new Mock<IVKTenantResolver>();
        resolver2.Setup(r => r.Order).Returns(100);
        resolver2.Setup(r => r.ResolveAsync(context, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<string>(VKMultiTenancyErrors.TenantNotFound));

        var pipeline = new TenantResolutionPipeline(new[] { resolver1.Object, resolver2.Object }, _loggerMock.Object);

        // Act
        var result = await pipeline.ResolveAsync(context);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("tenant-2");
        resolver2.Verify(r => r.ResolveAsync(context, It.IsAny<CancellationToken>()), Times.Once);
        resolver1.Verify(r => r.ResolveAsync(context, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ResolveAsync_ShouldReturnFailure_WhenNoResolverSucceeds()
    {
        // Arrange
        var context = new DefaultHttpContext();
        var resolver = new Mock<IVKTenantResolver>();
        resolver.Setup(r => r.Order).Returns(100);
        resolver.Setup(r => r.ResolveAsync(context, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<string>(VKMultiTenancyErrors.TenantNotFound));

        var pipeline = new TenantResolutionPipeline(new[] { resolver.Object }, _loggerMock.Object);

        // Act
        var result = await pipeline.ResolveAsync(context);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.FirstError.Should().Be(VKMultiTenancyErrors.TenantNotFound);
    }
}








