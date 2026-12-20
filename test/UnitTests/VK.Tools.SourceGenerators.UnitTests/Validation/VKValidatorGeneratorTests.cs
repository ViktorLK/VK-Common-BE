using System.Linq;
using FluentAssertions;
using VK.Tools.SourceGenerators.Validation;

namespace VK.Tools.SourceGenerators.UnitTests.Validation;

public sealed class VKValidatorGeneratorTests
{
    [Fact]
    public void Generate_ValidatableModel_EmitsValidatorAndCompilesCleanly()
    {
        const string source = """
using System.ComponentModel.DataAnnotations;
using VK.Blocks.Validation;

namespace VK.Blocks.Sample;

[VKValidate]
public sealed class CreateUserRequest
{
    [Required]
    [StringLength(50, MinimumLength = 3)]
    public string UserName { get; set; } = string.Empty;

    [Range(18, 120)]
    public int Age { get; set; }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKValidatorGenerator());

        runResult.GeneratedTrees.Should().NotBeEmpty();
        var combined = string.Join("\n", runResult.GeneratedTrees.Select(static t => t.ToString()));
        combined.Should().Contain("CreateUserRequest");
    }

    [Fact]
    public void Generate_AllBuiltInRuleKindsWithCascadeStopAndSensitiveData_CompilesCleanly()
    {
        const string source = """
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using VK.Blocks.Validation;

namespace VK.Blocks.Sample;

public enum UserTier
{
    Free = 0,
    Pro = 1
}

[VKValidate]
public sealed class AddressDto
{
    [Required]
    [MinLength(2)]
    [MaxLength(64)]
    public string City { get; set; } = string.Empty;
}

[VKValidate(CascadeMode = VKCascadeMode.Stop)]
public sealed class FullRegistrationRequest
{
    [Required]
    public Guid CorrelationId { get; set; }

    [Required]
    public Guid? OptionalTenantId { get; set; }

    [Required(AllowEmptyStrings = true)]
    [StringLength(100)]
    public string Bio { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [RegularExpression(@"^[A-Z]{2}\d{4}$")]
    public string InviteCode { get; set; } = string.Empty;

    [Required]
    [VKSensitiveData]
    public string Password { get; set; } = string.Empty;

    [Compare(nameof(Password))]
    [VKSensitiveData]
    public string ConfirmPassword { get; set; } = string.Empty;

    [Range(1, 999)]
    public int? BonusPoints { get; set; }

    [EnumDataType(typeof(UserTier))]
    public UserTier Tier { get; set; }

    [EnumDataType(typeof(UserTier))]
    public UserTier? FallbackTier { get; set; }

    [Required]
    [MinLength(1)]
    [MaxLength(5)]
    public List<string> Tags { get; set; } = new();

    [Required]
    [VKValidate]
    public AddressDto PrimaryAddress { get; set; } = new();

    [VKValidate]
    public List<AddressDto> SecondaryAddresses { get; set; } = new();
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Sample",
            extraReferences: GeneratorTestHelper.CoreReferences,
            new VKValidatorGenerator());

        var validatorSource = runResult.GeneratedTrees
            .Select(static t => t.ToString())
            .Should().ContainSingle(t => t.Contains("class FullRegistrationRequestValidator")).Subject;

        validatorSource.Should().Contain("_emailRegex");
        validatorSource.Should().Contain("_regex_InviteCode_0");
        validatorSource.Should().Contain("\"******\"");
        validatorSource.Should().Contain("EqualityComparer<string>.Default.Equals(model.ConfirmPassword, model.Password)");
        validatorSource.Should().Contain("Enum.IsDefined(typeof(");
        validatorSource.Should().Contain("new AddressDtoValidator()");
        validatorSource.Should().Contain("VKValidationResult.Failure(errors);");
    }
}
