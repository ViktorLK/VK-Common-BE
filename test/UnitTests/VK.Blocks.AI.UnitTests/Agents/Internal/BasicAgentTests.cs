using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI.Agents.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Agents.Internal;

public sealed class BasicAgentTests : VKUnitTestBase
{
    private static NoOpAgentsFactory CreateSut() => new();

    [Fact]
    public void CreateAgent_ValidInputs_ReturnsNoOpAgentInstance()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var agent = sut.CreateAgent("AgentName", "Agent description");

        // Assert
        agent.Should().BeSameAs(NoOpAgent.Instance);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateAgent_InvalidName_ThrowsArgumentException(string? invalidName)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        Action act = () => sut.CreateAgent(invalidName!, "Valid description");

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateAgent_InvalidDescription_ThrowsArgumentException(string? invalidDescription)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        Action act = () => sut.CreateAgent("ValidName", invalidDescription!);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void CreateAgentGroup_WhenCalled_ReturnsNoOpAgentGroupInstance()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var group = sut.CreateAgentGroup();

        // Assert
        group.Should().BeSameAs(NoOpAgentGroup.Instance);
    }

    [Fact]
    public void NoOpAgent_InstanceProperties_HaveExpectedDefaults()
    {
        // Arrange
        var agent = NoOpAgent.Instance;

        // Act & Assert
        agent.Name.Should().Be("NoOpAgent");
        agent.Description.Should().BeEmpty();
        agent.Instructions.Should().BeEmpty();
        agent.Tools.Should().BeEmpty();
        agent.Metadata.Should().BeEmpty();
    }

    [Fact]
    public async Task NoOpAgent_ExecuteAsync_ReturnsProviderNotConfiguredFailure()
    {
        // Arrange
        var agent = NoOpAgent.Instance;

        // Act
        var result = await agent.ExecuteAsync("Run task");

        // Assert
        result.Should().BeFailure(VKCoreErrors.Infrastructure.ProviderNotConfigured);
    }

    [Fact]
    public async Task NoOpAgentGroup_ExecuteAsync_ReturnsProviderNotConfiguredFailure()
    {
        // Arrange
        var group = NoOpAgentGroup.Instance;
        IReadOnlyList<IVKAgent> agents = [NoOpAgent.Instance];

        // Act
        var result = await group.ExecuteAsync("Coordinate task", agents);

        // Assert
        result.Should().BeFailure(VKCoreErrors.Infrastructure.ProviderNotConfigured);
    }

    [Fact]
    public void AgentsFeature_WhenEnabled_RegistersNoOpAgentsFactory()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddVKBlockMarker<VKCoreBlock>();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["VKBlocks:AI:Enabled"] = "true",
                ["VKBlocks:AI:Agents:Enabled"] = "true"
            })
            .Build();

        // Act
        services.AddVKAIBlock(configuration)
                .AddVKAgents();
        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IVKAgentFactory>();

        // Assert
        factory.Should().BeOfType<NoOpAgentsFactory>();
    }
}
