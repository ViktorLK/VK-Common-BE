using System.Security.Claims;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Options;
using VK.Blocks.Authorization.MinimumRank.Internal;

namespace VK.Blocks.Authorization.UnitTests.MinimumRank.Internal;

public sealed class DefaultRankProviderTests
{
    [Fact]
    public async Task GetRankAsync_WhenClaimPresent_ShouldReturnRank()
    {
        // Arrange
        var claimType = "rank";
        var options = new VKMinimumRankOptions { RankClaimType = claimType };
        var provider = new DefaultRankProvider(options, new VKAuthorizationOptions());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(claimType, "50")
        ]));

        // Act
        var result = await provider.GetRankAsync(user);

        // Assert
        result.Should().Be("50");
    }

    [Fact]
    public async Task GetRankAsync_WhenClaimMissing_ShouldReturnNull()
    {
        // Arrange
        var options = new VKMinimumRankOptions { RankClaimType = "rank" };
        var provider = new DefaultRankProvider(options, new VKAuthorizationOptions());
        var user = new ClaimsPrincipal(new ClaimsIdentity());

        // Act
        var result = await provider.GetRankAsync(user);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetRankAsync_WhenClaimPresent_ShouldReturnClaimValue()
    {
        // Arrange
        var claimType = "rank";
        var options = new VKMinimumRankOptions { RankClaimType = claimType };
        var provider = new DefaultRankProvider(options, new VKAuthorizationOptions());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(claimType, "Senior")
        ]));

        // Act
        var result = await provider.GetRankAsync(user);

        // Assert
        result.Should().Be("Senior");
    }

    [Fact]
    public async Task GetRankAsync_WhenOptionClaimTypeIsNull_ShouldFallbackToGlobalDefault()
    {
        // Arrange
        var options = new VKMinimumRankOptions { RankClaimType = null };
        var globalOptions = new VKAuthorizationOptions { RankClaimType = "global_rank" };
        var provider = new DefaultRankProvider(options, globalOptions);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("global_rank", "100")
        ]));

        // Act
        var result = await provider.GetRankAsync(user);

        // Assert
        result.Should().Be("100");
    }
}

