using System.Collections.Generic;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI.MEAI.Common.DependencyInjection.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Common.Shared;

public sealed class VKAIMEAIOptionsValidatorTests : VKUnitTestBase
{
    private static VKAIMEAIOptions CreateBaseOptions(Dictionary<string, VKAIMEAIProviderSettings>? providers = null) =>
        new()
        {
            ProviderSettings = providers ?? new Dictionary<string, VKAIMEAIProviderSettings>(),
            TransportResilience = new VKAIMEAITransportResilienceOptions
            {
                AllowNoOpResilience = true
            },
            ChainSettings = new()
            {
                EnableInjectionGuard = false,
                EnablePrivacy = false
            }
        };

    [Fact]
    public void Validate_EmptyProviders_ReturnsSuccess()
    {
        // Arrange
        using var sp = new ServiceCollection().BuildServiceProvider();
        var validator = new MEAIStartupValidator(sp);
        var options = CreateBaseOptions();

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_AllConfiguredProvidersRegistered_ReturnsSuccess()
    {
        // Arrange
        var adapterMock = GetMock<IVKMEAIProviderAdapter>();
        adapterMock.SetupGet(a => a.Provider).Returns(VKAIProviderType.OpenAI);

        var services = new ServiceCollection();
        services.AddSingleton(adapterMock.Object);
        using var sp = services.BuildServiceProvider();

        var validator = new MEAIStartupValidator(sp);
        var options = CreateBaseOptions(new Dictionary<string, VKAIMEAIProviderSettings>
        {
            ["default"] = new VKAIMEAIProviderSettings
            {
                Provider = VKAIProviderType.OpenAI,
                ApiKey = "test-key"
            }
        });

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_MissingProviderAdapter_ReturnsFailure()
    {
        // Arrange
        var adapterMock = GetMock<IVKMEAIProviderAdapter>();
        adapterMock.SetupGet(a => a.Provider).Returns(VKAIProviderType.OpenAI);

        var services = new ServiceCollection();
        services.AddSingleton(adapterMock.Object);
        using var sp = services.BuildServiceProvider();

        var validator = new MEAIStartupValidator(sp);
        var options = CreateBaseOptions(new Dictionary<string, VKAIMEAIProviderSettings>
        {
            ["ollama"] = new VKAIMEAIProviderSettings
            {
                Provider = VKAIProviderType.Ollama,
                Endpoint = "http://localhost:11434"
            }
        });

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("ollama");
        result.FailureMessage.Should().Contain("Ollama");
    }
}
