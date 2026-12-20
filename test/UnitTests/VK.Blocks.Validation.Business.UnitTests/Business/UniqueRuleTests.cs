using System.Threading.Tasks;
using VK.Blocks.Testing;
using VK.Blocks.Validation;
using VK.Blocks.Validation.Business;
using Xunit;

namespace VK.Blocks.Validation.Business.UnitTests.Business;

public sealed class UniqueRuleTests : VKUnitTestBase<UniqueRuleTests>
{
    private sealed record User(string Email);

    [Fact]
    public async Task ValidateAsync_WhenEmailUnique_ShouldSucceed()
    {
        var rule = new UniqueRule<User, string>(
            u => u.Email,
            (email, ct) => Task.FromResult(true),
            nameof(User.Email));

        var context = new VKValidationContext<User>(new User("unique@example.com"));
        var result = await rule.ValidateAsync(context);

        result.ShouldBeValid();
    }

    [Fact]
    public async Task ValidateAsync_WhenEmailDuplicate_ShouldFail()
    {
        var rule = new UniqueRule<User, string>(
            u => u.Email,
            (email, ct) => Task.FromResult(false),
            nameof(User.Email));

        var context = new VKValidationContext<User>(new User("duplicate@example.com"));
        var result = await rule.ValidateAsync(context);

        result.ShouldBeInvalid();
        result.ShouldHaveErrorCode(VKValidationCodes.Unique);
        result.ShouldHaveErrorFor(nameof(User.Email));
    }
}
