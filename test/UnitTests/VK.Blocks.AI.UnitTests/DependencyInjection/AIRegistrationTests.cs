using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VK.Blocks.AI.Audio.Speech.Internal;
using VK.Blocks.AI.Audio.Transcription.Internal;
using VK.Blocks.AI.Chat.Internal;
using VK.Blocks.AI.Governance.Internal;
using VK.Blocks.AI.Guardrails.Content.Internal;
using VK.Blocks.AI.Guardrails.Injection.Internal;
using VK.Blocks.AI.Guardrails.Privacy.Internal;
using VK.Blocks.AI.ImageGeneration.Internal;
using VK.Blocks.AI.Text.Internal;
using VK.Blocks.AI.Tokenics.Counting.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.DependencyInjection;

public sealed class AIRegistrationTests : VKUnitTestBase
{
    private static ServiceCollection CreateSut()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddVKBlockMarker<VKCoreBlock>();
        return services;
    }

    private static IConfiguration BuildConfiguration(IReadOnlyDictionary<string, string?> values)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
    }

    [Fact]
    public void AddVKAIBlock_WithNestedConfig_ShouldBindSubFeatureOptions()
    {
        // Arrange
        var services = CreateSut();
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["VKBlocks:AI:Enabled"] = "true",
            ["VKBlocks:AI:Chat:Enabled"] = "true",
            ["VKBlocks:AI:Chat:ModelId"] = "gpt-4-turbo-test"
        });

        // Act
        services.AddVKAIBlock(configuration)
                .AddVKChat();

        using var serviceProvider = services.BuildServiceProvider();
        var chatOptions = serviceProvider.GetRequiredService<IOptions<VKChatOptions>>().Value;

        // Assert
        chatOptions.ModelId.Should().Be("gpt-4-turbo-test");
    }

    [Fact]
    public void AddVKAIBlock_CalledMultipleTimes_RegistersInMemoryAICacheIdempotently()
    {
        // Arrange
        var services = CreateSut();
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["VKBlocks:AI:Enabled"] = "true"
        });

        // Act
        services.AddVKAIBlock(configuration).AddVKGovernance();
        services.AddVKAIBlock(configuration).AddVKGovernance();

        using var serviceProvider = services.BuildServiceProvider();
        var cache = serviceProvider.GetRequiredService<IVKAICache>();

        // Assert
        services.Count(d => d.ServiceType == typeof(IVKAICache)).Should().Be(1);
        cache.Should().BeOfType<InMemoryAICache>();
    }

    [Fact]
    public void AddVKAudioPillar_WhenEnabled_RegistersSpeechAndTranscriptionEngines()
    {
        // Arrange
        var services = CreateSut();
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["VKBlocks:AI:Enabled"] = "true",
            ["VKBlocks:AI:Audio:Enabled"] = "true",
            ["VKBlocks:AI:Audio:Speech:Enabled"] = "true",
            ["VKBlocks:AI:Audio:Transcription:Enabled"] = "true"
        });

        // Act
        services.AddVKAIBlock(configuration)
                .AddVKAudioPillar();

        using var serviceProvider = services.BuildServiceProvider();

        // Assert
        serviceProvider.GetRequiredService<IVKSpeechEngine>().Should().BeOfType<NoOpSpeechEngine>();
        serviceProvider.GetRequiredService<IVKTranscriptionEngine>().Should().BeOfType<NoOpTranscriptionEngine>();
    }

    [Fact]
    public void AddVKGuardrailsPillar_WhenEnabledWithChat_RegistersGuardrailsAndDecoratesChatEngine()
    {
        // Arrange
        var services = CreateSut();
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["VKBlocks:AI:Enabled"] = "true",
            ["VKBlocks:AI:Chat:Enabled"] = "true",
            ["VKBlocks:AI:Guardrails:Enabled"] = "true",
            ["VKBlocks:AI:Guardrails:Content:Enabled"] = "true",
            ["VKBlocks:AI:Guardrails:Privacy:Enabled"] = "true",
            ["VKBlocks:AI:Guardrails:Injection:Enabled"] = "true"
        });

        // Act
        services.AddVKAIBlock(configuration)
                .AddVKChat()
                .AddVKGuardrailsPillar();

        using var serviceProvider = services.BuildServiceProvider();

        // Assert
        serviceProvider.GetRequiredService<IVKModerationEngine>().Should().BeOfType<NoOpModerationEngine>();
        serviceProvider.GetRequiredService<IVKPrivacyFilter>().Should().BeOfType<DefaultPrivacyFilter>();
        serviceProvider.GetRequiredService<IVKInjectionDetector>().Should().BeOfType<DefaultInjectionDetector>();
        services.Should().ContainSingle(d => d.ServiceType == typeof(IVKChatEngine) && d.ImplementationFactory != null);
    }

    [Fact]
    public void AddVKTokenicsPillar_WhenEnabled_RegistersAllTokenicsServices()
    {
        // Arrange
        var services = CreateSut();
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["VKBlocks:AI:Enabled"] = "true",
            ["VKBlocks:AI:Tokenics:Enabled"] = "true",
            ["VKBlocks:AI:Tokenics:Counting:Enabled"] = "true"
        });

        // Act
        services.AddVKAIBlock(configuration)
                .AddVKTokenicsPillar();

        using var serviceProvider = services.BuildServiceProvider();

        // Assert
        serviceProvider.GetRequiredService<IVKTokenCounter>().Should().BeOfType<DefaultTokenCounter>();
    }

    [Fact]
    public void AddVKKeyedChatEngine_WithEnumKey_RegistersBothEnumAndStringKeys()
    {
        // Arrange
        var services = CreateSut();

        // Act
        services.AddVKKeyedChatEngine<NoOpChatEngine>(VKAIProviderType.OpenAI);
        using var serviceProvider = services.BuildServiceProvider();

        // Assert
        serviceProvider.GetRequiredKeyedService<IVKChatEngine>(VKAIProviderType.OpenAI)
            .Should().BeOfType<NoOpChatEngine>();
        serviceProvider.GetRequiredKeyedService<IVKChatEngine>(VKAIProviderType.OpenAI.ToString())
            .Should().BeOfType<NoOpChatEngine>();
    }

    [Fact]
    public void AddVKKeyedChatEngine_WithStringKey_RegistersStringKey()
    {
        // Arrange
        var services = CreateSut();
        const string providerKey = "custom-provider";

        // Act
        services.AddVKKeyedChatEngine<NoOpChatEngine>(providerKey);
        using var serviceProvider = services.BuildServiceProvider();

        // Assert
        serviceProvider.GetRequiredKeyedService<IVKChatEngine>(providerKey)
            .Should().BeOfType<NoOpChatEngine>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddVKKeyedChatEngine_NullOrWhitespaceStringKey_ThrowsArgumentException(string? invalidKey)
    {
        // Arrange
        var services = CreateSut();

        // Act
        Action act = () => services.AddVKKeyedChatEngine<NoOpChatEngine>(invalidKey!);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AddVKKeyedTextEngine_WithEnumKey_RegistersBothEnumAndStringKeys()
    {
        // Arrange
        var services = CreateSut();

        // Act
        services.AddVKKeyedTextEngine<NoOpTextEngine>(VKAIProviderType.Anthropic);
        using var serviceProvider = services.BuildServiceProvider();

        // Assert
        serviceProvider.GetRequiredKeyedService<IVKTextEngine>(VKAIProviderType.Anthropic)
            .Should().BeOfType<NoOpTextEngine>();
        serviceProvider.GetRequiredKeyedService<IVKTextEngine>(VKAIProviderType.Anthropic.ToString())
            .Should().BeOfType<NoOpTextEngine>();
    }

    [Fact]
    public void AddVKKeyedImageGenerationEngine_WithEnumKey_RegistersBothEnumAndStringKeys()
    {
        // Arrange
        var services = CreateSut();

        // Act
        services.AddVKKeyedImageGenerationEngine<NoOpImageGenerationEngine>(VKAIProviderType.Google);
        using var serviceProvider = services.BuildServiceProvider();

        // Assert
        serviceProvider.GetRequiredKeyedService<IVKImageGenerationEngine>(VKAIProviderType.Google)
            .Should().BeOfType<NoOpImageGenerationEngine>();
        serviceProvider.GetRequiredKeyedService<IVKImageGenerationEngine>(VKAIProviderType.Google.ToString())
            .Should().BeOfType<NoOpImageGenerationEngine>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ChatFeatureOptionsValidator_InvalidMaxAutoToolRounds_ReturnsFailure(int invalidRounds)
    {
        // Arrange
        var services = CreateSut();
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["VKBlocks:AI:Enabled"] = "true",
            ["VKBlocks:AI:Chat:Enabled"] = "true"
        });
        services.AddVKAIBlock(configuration)
                .AddVKChat(o => o with { MaxAutoToolRounds = invalidRounds });
        using var serviceProvider = services.BuildServiceProvider();

        // Act
        Action act = () => _ = serviceProvider.GetRequiredService<IOptions<VKChatOptions>>().Value;

        // Assert
        act.Should().Throw<OptionsValidationException>()
            .WithMessage("*MaxAutoToolRounds*");
    }

    [Theory]
    [InlineData(-0.1f)]
    [InlineData(2.1f)]
    public void ChatFeatureOptionsValidator_TemperatureOutOfRange_ReturnsFailure(float invalidTemperature)
    {
        // Arrange
        var services = CreateSut();
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["VKBlocks:AI:Enabled"] = "true",
            ["VKBlocks:AI:Chat:Enabled"] = "true"
        });
        services.AddVKAIBlock(configuration)
                .AddVKChat(o => o with { Temperature = invalidTemperature });
        using var serviceProvider = services.BuildServiceProvider();

        // Act
        Action act = () => _ = serviceProvider.GetRequiredService<IOptions<VKChatOptions>>().Value;

        // Assert
        act.Should().Throw<OptionsValidationException>()
            .WithMessage("*Temperature*");
    }

    [Theory]
    [InlineData(-0.1f)]
    [InlineData(1.1f)]
    public void ChatFeatureOptionsValidator_TopPOutOfRange_ReturnsFailure(float invalidTopP)
    {
        // Arrange
        var services = CreateSut();
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["VKBlocks:AI:Enabled"] = "true",
            ["VKBlocks:AI:Chat:Enabled"] = "true"
        });
        services.AddVKAIBlock(configuration)
                .AddVKChat(o => o with { TopP = invalidTopP });
        using var serviceProvider = services.BuildServiceProvider();

        // Act
        Action act = () => _ = serviceProvider.GetRequiredService<IOptions<VKChatOptions>>().Value;

        // Assert
        act.Should().Throw<OptionsValidationException>()
            .WithMessage("*TopP*");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SpeechFeatureOptionsValidator_EmptyVoice_ReturnsFailure(string invalidVoice)
    {
        // Arrange
        var services = CreateSut();
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["VKBlocks:AI:Enabled"] = "true",
            ["VKBlocks:AI:Audio:Enabled"] = "true",
            ["VKBlocks:AI:Audio:Speech:Enabled"] = "true"
        });
        services.AddVKAIBlock(configuration)
                .AddVKAudioPillar()
                .AddVKSpeech(o => o with { Voice = invalidVoice });
        using var serviceProvider = services.BuildServiceProvider();

        // Act
        Action act = () => _ = serviceProvider.GetRequiredService<IOptions<VKSpeechOptions>>().Value;

        // Assert
        act.Should().Throw<OptionsValidationException>()
            .WithMessage("*Voice*");
    }
}
