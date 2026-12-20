using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Authorization.Common.Diagnostics.Internal;

namespace VK.Blocks.Authorization.UnitTests.Diagnostics.Internal;

public sealed class AuthorizationMetadataProviderTests
{
    [Fact]
    public async Task GetSecurityTopologyAsync_ReturnsValidTopology()
    {
        // Arrange
        var provider = new AuthorizationMetadataProvider();
        var services = new ServiceCollection();
        var sp = services.BuildServiceProvider();

        // Act
        var topology = await provider.GetSecurityTopologyAsync(sp, CancellationToken.None);

        // Assert
        topology.Should().NotBeNull();
        topology.Module.Should().Be(VKAuthorizationBlock.BlockName);
        topology.Endpoints.Should().NotBeNull();
        topology.Catalogs.Should().ContainKey("Permissions");
        topology.Catalogs.Should().ContainKey("Handlers");
    }
}

