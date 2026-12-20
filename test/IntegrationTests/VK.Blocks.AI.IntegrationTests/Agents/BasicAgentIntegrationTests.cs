using System;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI;
using VK.Blocks.AI.SemanticKernel;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.AI.IntegrationTests.Agents;

[Trait("Category", "Integration")]
public class BasicAgentIntegrationTests
{
    private IServiceProvider BuildServiceProvider()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.IntegrationTests.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var services = new ServiceCollection();

        // Add minimal required services for Logging and Options
        services.AddLogging();

        // Register VK Blocks
        services.AddVKCoreBlock(configuration);
        services.AddVKAIBlock(configuration).AddVKAIDefaultFeatures();
        services.AddVKAISemanticKernelBlock(configuration);

        return services.BuildServiceProvider();
    }

    [Fact]
    // Remove the Skip parameter to run this test locally when your LLM is running
    public async Task Agent_WithRealLLM_ReturnsResponse()
    {
        // Arrange
        using var serviceProvider = (ServiceProvider)BuildServiceProvider();

        var agentFactory = serviceProvider.GetRequiredService<IVKAgentFactory>();
        var agent = agentFactory.CreateAgent(
            name: "TestAssistant",
            description: "A test assistant to verify LLM connection.",
            tools: Array.Empty<IVKAtomicTool>());

        var prompt = "Please reply with exactly one word: PONG.";

        // Act
        var result = await agent.ExecuteAsync(prompt);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNullOrWhiteSpace();
        result.Value.ToUpperInvariant().Should().Contain("PONG");
    }
}


