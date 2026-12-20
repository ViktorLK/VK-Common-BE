using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using VK.Blocks.AI;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Routing.Internal;
using VK.Blocks.AI.Synapse.UnitTests.Builders;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.AI.Synapse.UnitTests.Routing;

/// <summary>
/// Unit tests for <see cref="DefaultAIProviderPool"/>.
/// Follows AP.01, CS.01, CS.03, and DL.01.
/// </summary>
public sealed class DefaultAIProviderPoolTests
{
    private readonly Mock<IVKAIConnectionStore> _connectionStoreMock = new();

    [Fact]
    public async Task GetAvailablePoolAsync_CombinesStaticOptionsAndStoreConnections()
    {
        // Arrange
        var staticOptionMock = new Mock<IVKAIProviderOptions>();
        staticOptionMock.Setup(o => o.Provider).Returns(VKAIProviderType.OpenAI);
        staticOptionMock.Setup(o => o.ModelId).Returns(VKAIModelIds.OpenAI.Gpt6Luna);
        staticOptionMock.Setup(o => o.Metadata).Returns(new Dictionary<string, string>());

        var storeConnection = new VKAIConnectionBuilder()
            .WithId("store-conn")
            .Build();

        _connectionStoreMock.Setup(s => s.GetConnectionListAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IEnumerable<VKAIConnection>>([storeConnection]));

        var pool = new DefaultAIProviderPool(
            [staticOptionMock.Object],
            _connectionStoreMock.Object);

        // Act
        var result = await pool.GetAvailablePoolAsync(CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        result.Value.Should().Contain(c => c.Provider == VKAIProviderType.OpenAI && c.ModelId == VKAIModelIds.OpenAI.Gpt6Luna);
        result.Value.Should().Contain(storeConnection);
    }
}
