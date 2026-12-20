using System;
using System.Security.Claims;
using System.Threading.Tasks;
using FluentAssertions;
using VK.Blocks.Authorization.DynamicPolicies.Internal;


namespace VK.Blocks.Authorization.UnitTests.DynamicPolicies.Internal;

public sealed class DefaultDynamicPoliciesProviderTests
{
    private readonly DefaultDynamicPoliciesProvider _provider = new(TimeProvider.System);

    [Fact]
    public async Task GetAttributeValueAsync_WhenClaimExists_ReturnsValue()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("Department", "IT"),
            new Claim("Level", "5")
        }));

        // Act
        var result = await _provider.GetAttributeValueAsync(user, "Department");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("IT");
    }

    [Fact]
    public async Task GetAttributeValueAsync_WhenClaimDoesNotExist_ReturnsFailure()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("Department", "IT"),
            new Claim("Level", "5")
        }));

        // Act
        var result = await _provider.GetAttributeValueAsync(user, "NonExistent");

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Should().Be(VKAuthorizationErrors.AttributeNotFound);
    }
}
