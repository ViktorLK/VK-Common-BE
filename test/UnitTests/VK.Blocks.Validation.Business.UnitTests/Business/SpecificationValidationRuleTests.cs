using System.Threading.Tasks;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using VK.Blocks.Validation;
using VK.Blocks.Validation.Business;
using Xunit;

namespace VK.Blocks.Validation.Business.UnitTests.Business;

public sealed class SpecificationValidationRuleTests : VKUnitTestBase<SpecificationValidationRuleTests>
{
    private sealed record Account(decimal Balance);

    private sealed class SolvencySpecification : VKSpecification<Account>
    {
        public SolvencySpecification() : base(a => a.Balance >= 0) { }
    }

    [Fact]
    public async Task ValidateAsync_WhenSpecificationSatisfied_ShouldSucceed()
    {
        var spec = new SolvencySpecification();
        var rule = new SpecificationValidationRule<Account>(spec, nameof(Account.Balance));

        var validAccount = new Account(100m);
        var result = await rule.ValidateAsync(validAccount);

        result.ShouldBeValid();
    }

    [Fact]
    public async Task ValidateAsync_WhenSpecificationViolated_ShouldFail()
    {
        var spec = new SolvencySpecification();
        var rule = new SpecificationValidationRule<Account>(spec, nameof(Account.Balance));

        var invalidAccount = new Account(-50m);
        var result = await rule.ValidateAsync(invalidAccount);

        result.ShouldBeInvalid();
        result.ShouldHaveErrorFor(nameof(Account.Balance));
        result.ShouldHaveErrorCode(VKValidationCodes.Specification);
    }
}
