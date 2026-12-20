using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VK.Blocks.Testing;
using VK.Blocks.Validation;
using VK.Blocks.Validation.Web.Filters.Internal;
using Xunit;

namespace VK.Blocks.Validation.Web.UnitTests.Filters;

public sealed class ValidationEndpointFilterTests : VKUnitTestBase<ValidationEndpointFilterTests>
{

    private sealed record RequestDto(string Name);

    [Fact]
    public async Task InvokeAsync_WhenValid_ShouldCallNextDelegate()
    {
        var services = new ServiceCollection();
        var mockPipeline = new Mock<IVKValidationPipeline>();
        mockPipeline.Setup(p => p.ValidateAsync(It.IsAny<object>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKValidationResult.Success());

        services.AddSingleton(mockPipeline.Object);
        var provider = services.BuildServiceProvider();

        var httpContext = new DefaultHttpContext { RequestServices = provider };
        var filter = new ValidationEndpointFilter();

        var invocationContext = EndpointFilterInvocationContext.Create(httpContext, new RequestDto("valid"));
        var nextCalled = false;

        var result = await filter.InvokeAsync(invocationContext, ctx =>
        {
            nextCalled = true;
            return ValueTask.FromResult<object?>("OK");
        });

        Assert.True(nextCalled);
        Assert.Equal("OK", result);
    }

    [Fact]
    public async Task InvokeAsync_WhenInvalid_ShouldReturnValidationProblemResult()
    {
        var services = new ServiceCollection();
        var mockPipeline = new Mock<IVKValidationPipeline>();
        mockPipeline.Setup(p => p.ValidateAsync(It.IsAny<object>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKValidationResult.Failure("Name", "Name cannot be empty", VKValidationCodes.Required));

        services.AddSingleton(mockPipeline.Object);
        var provider = services.BuildServiceProvider();

        var httpContext = new DefaultHttpContext { RequestServices = provider };
        var filter = new ValidationEndpointFilter();

        var invocationContext = EndpointFilterInvocationContext.Create(httpContext, new RequestDto(""));

        var result = await filter.InvokeAsync(invocationContext, ctx => ValueTask.FromResult<object?>("OK"));

        Assert.NotNull(result);
        Assert.IsAssignableFrom<IValueHttpResult>(result);
    }
}
