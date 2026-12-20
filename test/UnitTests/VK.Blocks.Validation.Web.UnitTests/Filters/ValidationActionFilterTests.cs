using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.Testing;
using VK.Blocks.Validation;
using VK.Blocks.Validation.Web.Filters.Internal;
using Xunit;

namespace VK.Blocks.Validation.Web.UnitTests.Filters;

public sealed class ValidationActionFilterTests : VKUnitTestBase<ValidationActionFilterTests>
{
    private sealed record Dto([VKValidate] string Name);

    [Fact]
    public async Task OnActionExecutionAsync_WhenNoValidateAttribute_ShouldProceed()
    {
        var mockPipeline = new Mock<IVKValidationPipeline>();
        var filter = new ValidationActionFilter(mockPipeline.Object, NullLogger<ValidationActionFilter>.Instance);

        var actionContext = new ActionContext(
            new DefaultHttpContext(),
            new RouteData(),
            new ActionDescriptor
            {
                Parameters = new List<ParameterDescriptor>()
            });

        var context = new ActionExecutingContext(
            actionContext,
            new List<IFilterMetadata>(),
            new Dictionary<string, object?>(),
            new object());

        var nextCalled = false;
        ActionExecutionDelegate next = () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(actionContext, new List<IFilterMetadata>(), new object()));
        };

        await filter.OnActionExecutionAsync(context, next);

        Assert.True(nextCalled);
    }
}
