using System.Threading.Tasks;
using VK.Blocks.Testing;
using VK.Blocks.Validation;
using Xunit;

namespace VK.Blocks.Validation.Rules.UnitTests.Validators;

public sealed class VKAbstractValidatorTests : VKUnitTestBase<VKAbstractValidatorTests>
{
    private sealed record Customer(string Name, string Email, int Age);

    private sealed class CustomerValidator : VKAbstractValidator<Customer>
    {
        public CustomerValidator()
        {
            RuleFor(x => x.Name).NotEmpty().Length(2, 50);
            RuleFor(x => x.Email).NotEmpty().EmailAddress();
            RuleFor(x => x.Age).InclusiveBetween(18, 100);
        }
    }

    [Fact]
    public async Task ValidateAsync_WithValidCustomer_ShouldSucceed()
    {
        var validator = new CustomerValidator();
        var customer = new Customer("John Doe", "john@example.com", 30);

        var result = await validator.ValidateAsync(customer);

        result.ShouldBeValid();
    }

    [Fact]
    public async Task ValidateAsync_WithInvalidCustomer_ShouldFailWithErrors()
    {
        var validator = new CustomerValidator();
        var customer = new Customer("", "not-email", 10);

        var result = await validator.ValidateAsync(customer);

        result.ShouldBeInvalid();
        result.ShouldHaveErrorFor(nameof(Customer.Name));
        result.ShouldHaveErrorFor(nameof(Customer.Email));
        result.ShouldHaveErrorFor(nameof(Customer.Age));
    }
}
