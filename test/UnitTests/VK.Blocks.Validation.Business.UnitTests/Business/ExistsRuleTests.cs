using System.Threading.Tasks;
using VK.Blocks.Testing;
using VK.Blocks.Validation;
using VK.Blocks.Validation.Business;
using Xunit;

namespace VK.Blocks.Validation.Business.UnitTests.Business;

public sealed class ExistsRuleTests : VKUnitTestBase<ExistsRuleTests>
{
    private sealed record Order(int CustomerId);

    [Fact]
    public async Task ValidateAsync_WhenEntityExists_ShouldSucceed()
    {
        var rule = new ExistsRule<Order, int>(
            o => o.CustomerId,
            (id, ct) => Task.FromResult(true),
            nameof(Order.CustomerId));

        var context = new VKValidationContext<Order>(new Order(101));
        var result = await rule.ValidateAsync(context);

        result.ShouldBeValid();
    }

    [Fact]
    public async Task ValidateAsync_WhenEntityDoesNotExist_ShouldFail()
    {
        var rule = new ExistsRule<Order, int>(
            o => o.CustomerId,
            (id, ct) => Task.FromResult(false),
            nameof(Order.CustomerId));

        var context = new VKValidationContext<Order>(new Order(999));
        var result = await rule.ValidateAsync(context);

        result.ShouldBeInvalid();
        result.ShouldHaveErrorCode(VKValidationCodes.Exists);
    }
}
