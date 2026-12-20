using System;
using System.Collections.Generic;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VK.Blocks.AI;
using VK.Blocks.AI.MEAI;
using VK.Blocks.Core;
using VK.Blocks.Resilience;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.DependencyInjection;

public sealed class AIMEAIRegistrationTests : VKUnitTestBase
{
    [Fact]
    public void AddVKAIMEAI_RegistersCoreServicesAndValidator()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        // Act
        services.AddVKCoreBlock(configuration);
        services.AddVKResilienceBlock(configuration);
        services.AddVKAIBlock(configuration);
        services.AddVKAIMEAIBlock(configuration);

        // Assert
        services.Should().Contain(d => d.ServiceType == typeof(TimeProvider));
        services.Should().Contain(d => d.ServiceType == typeof(IValidateOptions<VKAIMEAIOptions>));
    }

    [Fact]
    public void ResolveProviderOptions_EmptyProviders_ThrowsInvalidOperationException()
    {
        // Arrange
        var options = new VKAIMEAIOptions
        {
            ProviderSettings = new Dictionary<string, VKAIMEAIProviderSettings>()
        };

        // Act
        var act = () => VKAIMEAIBlock.ResolveProviderOptions(options, null);

        // Assert
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ResolveProviderOptions_DirectKeyMatch_ReturnsMatchingProvider()
    {
        // Arrange
        var ollamaOptions = new VKAIMEAIProviderSettings
        {
            Provider = VKAIProviderType.Ollama,
            Endpoint = "http://localhost:11434"
        };
        var options = new VKAIMEAIOptions
        {
            DefaultProvider = "default",
            ProviderSettings = new Dictionary<string, VKAIMEAIProviderSettings>
            {
                ["default"] = new VKAIMEAIProviderSettings { Provider = VKAIProviderType.OpenAI, ApiKey = "k1" },
                ["ollama"] = ollamaOptions
            }
        };

        // Act
        var resolved = VKAIMEAIBlock.ResolveProviderOptions(options, "ollama");

        // Assert
        resolved.Should().BeSameAs(ollamaOptions);
    }

    [Fact]
    public void ResolveProviderOptions_EnumKeyMatch_ReturnsMatchingProvider()
    {
        // Arrange
        var ollamaOptions = new VKAIMEAIProviderSettings
        {
            Provider = VKAIProviderType.Ollama,
            Endpoint = "http://localhost:11434"
        };
        var options = new VKAIMEAIOptions
        {
            DefaultProvider = "default",
            ProviderSettings = new Dictionary<string, VKAIMEAIProviderSettings>
            {
                ["default"] = new VKAIMEAIProviderSettings { Provider = VKAIProviderType.OpenAI, ApiKey = "k1" },
                ["local"] = ollamaOptions
            }
        };

        // Act
        var resolved = VKAIMEAIBlock.ResolveProviderOptions(options, VKAIProviderType.Ollama);

        // Assert
        resolved.Should().BeSameAs(ollamaOptions);
    }
}
