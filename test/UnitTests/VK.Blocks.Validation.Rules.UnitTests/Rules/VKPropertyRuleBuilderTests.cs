using System.Threading.Tasks;
using VK.Blocks.Testing;
using VK.Blocks.Validation;
using VK.Blocks.Validation.Rules;
using Xunit;

namespace VK.Blocks.Validation.Rules.UnitTests.Rules;

public sealed class VKPropertyRuleBuilderTests : VKUnitTestBase<VKPropertyRuleBuilderTests>
{
    private sealed record User(string Name, string Password);

    [Fact]
    public async Task AsSensitive_ShouldMaskAttemptedValueInValidationError()
    {
        var builder = new VKPropertyRuleBuilder<User, string>(u => u.Password, nameof(User.Password));
        builder.NotEmpty().Length(8, 32).AsSensitive();

        var context = new VKValidationContext<User>(new User("alice", "123"));
        var result = await builder.ValidateAsync(context);

        result.ShouldBeInvalid();
        result.ShouldHaveErrorFor(nameof(User.Password));
        var error = result.Errors[0];
        Assert.Equal("******", error.AttemptedValue);
    }

    [Fact]
    public async Task When_ConditionFalse_ShouldSkipRule()
    {
        var builder = new VKPropertyRuleBuilder<User, string>(u => u.Name, nameof(User.Name));
        builder.NotEmpty().When(u => u.Name.Length > 0);

        var context = new VKValidationContext<User>(new User("", "pass1234"));
        var result = await builder.ValidateAsync(context);

        result.ShouldBeValid();
    }
}
