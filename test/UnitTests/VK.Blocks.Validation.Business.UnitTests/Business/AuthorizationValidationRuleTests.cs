using System.Threading.Tasks;
using VK.Blocks.Testing;
using VK.Blocks.Validation;
using VK.Blocks.Validation.Business;
using Xunit;

namespace VK.Blocks.Validation.Business.UnitTests.Business;

public sealed class AuthorizationValidationRuleTests : VKUnitTestBase<AuthorizationValidationRuleTests>
{
    private sealed record UpdateProfileCommand(string TargetUserId);

    [Fact]
    public async Task ValidateAsync_WhenAuthorized_ShouldSucceed()
    {
        var rule = new AuthorizationValidationRule<UpdateProfileCommand>(
            (ctx, ct) => Task.FromResult(ctx.Context.UserId == ctx.Model.TargetUserId));

        var context = new VKValidationContext<UpdateProfileCommand>(
            new UpdateProfileCommand("user-1"),
            new VKValidationContext(userId: "user-1"));

        var result = await rule.ValidateAsync(context);

        result.ShouldBeValid();
    }

    [Fact]
    public async Task ValidateAsync_WhenUnauthorized_ShouldFailWithUnauthorizedCode()
    {
        var rule = new AuthorizationValidationRule<UpdateProfileCommand>(
            (ctx, ct) => Task.FromResult(ctx.Context.UserId == ctx.Model.TargetUserId));

        var context = new VKValidationContext<UpdateProfileCommand>(
            new UpdateProfileCommand("user-2"),
            new VKValidationContext(userId: "user-1"));

        var result = await rule.ValidateAsync(context);

        result.ShouldBeInvalid();
        result.ShouldHaveErrorCode(VKValidationCodes.Unauthorized);
    }
}
