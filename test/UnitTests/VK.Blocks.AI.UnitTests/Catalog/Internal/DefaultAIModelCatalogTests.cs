using System;
using System.Collections.Generic;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VK.Blocks.AI.Catalog.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Catalog.Internal;

public sealed class DefaultAIModelCatalogTests : VKUnitTestBase
{
    private static DefaultAIModelCatalog CreateSut() => new();

    [Theory]
    [InlineData(VKAIProviderType.OpenAI, VKAIModelIds.OpenAI.Gpt6Astra, 1048576, 131072, true, true)]
    [InlineData(VKAIProviderType.OpenAI, VKAIModelIds.OpenAI.Gpt61Sol, 1048576, 131072, true, true)]
    [InlineData(VKAIProviderType.OpenAI, VKAIModelIds.OpenAI.Gpt6Sol, 1048576, 131072, true, true)]
    [InlineData(VKAIProviderType.OpenAI, VKAIModelIds.OpenAI.Gpt6Luna, 1048576, 131072, true, true)]
    [InlineData(VKAIProviderType.Anthropic, VKAIModelIds.Anthropic.ClaudeFable52, 1048576, 131072, true, true)]
    [InlineData(VKAIProviderType.Anthropic, VKAIModelIds.Anthropic.ClaudeOpus55, 1048576, 131072, true, true)]
    [InlineData(VKAIProviderType.Anthropic, VKAIModelIds.Anthropic.ClaudeSonnet55, 1048576, 131072, true, true)]
    [InlineData(VKAIProviderType.Anthropic, VKAIModelIds.Anthropic.ClaudeHaiku55, 1048576, 131072, true, true)]
    [InlineData(VKAIProviderType.Google, VKAIModelIds.Google.Gemini4Argon, 1048576, 65536, true, true)]
    [InlineData(VKAIProviderType.Google, VKAIModelIds.Google.Gemini38Flash, 1048576, 65536, true, true)]
    [InlineData(VKAIProviderType.XAI, VKAIModelIds.XAI.Grok47, 500000, 65536, true, true)]
    [InlineData(VKAIProviderType.DeepSeek, VKAIModelIds.DeepSeek.V4Pro, 1048576, 393216, true, true)]
    [InlineData(VKAIProviderType.DeepSeek, VKAIModelIds.DeepSeek.V4Flash, 1048576, 393216, true, true)]
    [InlineData(VKAIProviderType.Mistral, VKAIModelIds.Mistral.Large4, 256000, 32768, true, false)]
    [InlineData(VKAIProviderType.Mistral, VKAIModelIds.Mistral.Large3, 256000, 32768, true, false)]
    [InlineData(VKAIProviderType.Mistral, VKAIModelIds.Mistral.Medium35, 256000, 32768, true, false)]
    [InlineData(VKAIProviderType.Mistral, VKAIModelIds.Mistral.Small4, 256000, 32768, true, false)]
    [InlineData(VKAIProviderType.Ollama, "qwen3.5:32b", 262144, 16384, false, false)]
    [InlineData(VKAIProviderType.Ollama, "gemma4:27b", 131072, 16384, false, false)]
    [InlineData(VKAIProviderType.Ollama, VKAIModelIds.Ollama.GptOss120B, 131072, 16384, false, true)]
    [InlineData(VKAIProviderType.Ollama, VKAIModelIds.Ollama.GptOss20B, 131072, 16384, false, true)]
    public void GetAIModelMetadata_PreloadedModel_ReturnsExactMetadata(
        VKAIProviderType provider,
        string modelId,
        int expectedContextWindow,
        int expectedMaxOutput,
        bool expectedStructuredOutput,
        bool expectedReasoning)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var metadata = sut.GetAIModelMetadata(provider, modelId);

        // Assert
        metadata.Provider.Should().Be(provider);
        metadata.ModelId.Should().Be(modelId);
        metadata.ContextWindowSize.Should().Be(expectedContextWindow);
        metadata.MaxOutputTokens.Should().Be(expectedMaxOutput);
        metadata.SupportsStructuredOutput.Should().Be(expectedStructuredOutput);
        metadata.SupportsReasoning.Should().Be(expectedReasoning);
    }

    [Fact]
    public void GetAIModelMetadata_Gemini38Flash_IncludesReasoningEffortLevels()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var metadata = sut.GetAIModelMetadata(VKAIProviderType.Google, VKAIModelIds.Google.Gemini38Flash);

        // Assert
        metadata.ReasoningEffortLevels.Should().BeEquivalentTo(new[] { "low", "medium", "high" });
    }

    [Fact]
    public void Register_NullMetadata_ThrowsArgumentNullException()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = () => sut.Register(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Register_CustomModel_RegistersAndOverridesExistingEntry()
    {
        // Arrange
        var sut = CreateSut();
        var custom = new VKAIModelMetadata
        {
            Provider = VKAIProviderType.OpenAI,
            ModelId = VKAIModelIds.OpenAI.Gpt6Astra,
            ContextWindowSize = 2000000,
            MaxOutputTokens = 262144,
            SupportsStructuredOutput = true,
            SupportsReasoning = true
        };

        // Act
        sut.Register(custom);
        var result = sut.GetAIModelMetadata(VKAIProviderType.OpenAI, VKAIModelIds.OpenAI.Gpt6Astra.ToUpperInvariant());

        // Assert
        result.Should().Be(custom);
    }

    [Fact]
    public void GetAIModelMetadata_CompositeKeyVsModelIdOnly_DisambiguatesByProvider()
    {
        // Arrange
        var sut = CreateSut();
        var openAiShared = new VKAIModelMetadata
        {
            Provider = VKAIProviderType.OpenAI,
            ModelId = "shared-custom-model",
            ContextWindowSize = 64000,
            MaxOutputTokens = 8192
        };
        var azureShared = new VKAIModelMetadata
        {
            Provider = VKAIProviderType.AzureOpenAI,
            ModelId = "shared-custom-model",
            ContextWindowSize = 128000,
            MaxOutputTokens = 16384
        };

        sut.Register(openAiShared);
        sut.Register(azureShared);

        // Act
        var openAiResult = sut.GetAIModelMetadata(VKAIProviderType.OpenAI, "shared-custom-model");
        var azureResult = sut.GetAIModelMetadata(VKAIProviderType.AzureOpenAI, "shared-custom-model");
        var customResult = sut.GetAIModelMetadata(VKAIProviderType.Custom, "shared-custom-model");

        // Assert
        openAiResult.Should().Be(openAiShared);
        azureResult.Should().Be(azureShared);
        customResult.Provider.Should().Be(VKAIProviderType.Custom);
        customResult.IsKnown.Should().BeFalse();
        customResult.ContextWindowSize.Should().Be(0);
        customResult.MaxOutputTokens.Should().Be(0);
    }

    [Theory]
    [InlineData(VKAIProviderType.Custom, "claude-future-9")]
    [InlineData(VKAIProviderType.Custom, "gemini-next-pro")]
    [InlineData(VKAIProviderType.Custom, "deepseek-v5")]
    [InlineData(VKAIProviderType.Custom, "grok-9")]
    [InlineData(VKAIProviderType.Custom, "mistral-next")]
    [InlineData(VKAIProviderType.Custom, "gpt-6-mini")]
    public void GetAIModelMetadata_UnlistedModel_ReturnsExplicitUnknownMetadata(
        VKAIProviderType provider,
        string modelId)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var metadata = sut.GetAIModelMetadata(provider, modelId);

        // Assert
        metadata.Provider.Should().Be(provider);
        metadata.ModelId.Should().Be(modelId);
        metadata.IsKnown.Should().BeFalse();
        metadata.ContextWindowSize.Should().Be(0);
        metadata.MaxOutputTokens.Should().Be(0);
    }

    [Fact]
    public void GetAIModelMetadata_UnknownProviderAndModel_ReturnsExplicitUnknownMetadata()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var metadata = sut.GetAIModelMetadata(VKAIProviderType.Custom, "completely-unknown-model");

        // Assert
        metadata.Provider.Should().Be(VKAIProviderType.Custom);
        metadata.ModelId.Should().Be("completely-unknown-model");
        metadata.IsKnown.Should().BeFalse();
        metadata.ContextWindowSize.Should().Be(0);
        metadata.MaxOutputTokens.Should().Be(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void GetAIModelMetadata_NullOrWhitespaceModelId_ReturnsUnknownMetadataWithProvider(string? modelId)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var metadata = sut.GetAIModelMetadata(VKAIProviderType.Anthropic, modelId!);

        // Assert
        metadata.Provider.Should().Be(VKAIProviderType.Anthropic);
        metadata.ModelId.Should().Be(string.Empty);
        metadata.IsKnown.Should().BeFalse();
        metadata.ContextWindowSize.Should().Be(0);
        metadata.MaxOutputTokens.Should().Be(0);
    }

    [Fact]
    public void CatalogFeature_WithCustomModelsOption_RegistersPopulatedCatalogAndStore()
    {
        // Arrange
        var sectionMock = GetMock<IConfigurationSection>();
        sectionMock.Setup(s => s.GetChildren()).Returns(new List<IConfigurationSection>());
        sectionMock.Setup(s => s.GetSection(It.IsAny<string>())).Returns(sectionMock.Object);

        var configMock = GetMock<IConfiguration>();
        configMock.Setup(c => c.GetSection(It.IsAny<string>())).Returns(sectionMock.Object);

        var customModel = new VKAIModelMetadata
        {
            Provider = VKAIProviderType.Custom,
            ModelId = "enterprise-local-70b",
            ContextWindowSize = 32768,
            MaxOutputTokens = 4096,
            SupportsStructuredOutput = true
        };

        var services = new ServiceCollection();
        services.AddVKBlockMarker<VKCoreBlock>();

        // Act
        services.AddVKAIBlock(configMock.Object)
            .AddVKCatalog(options => options with { CustomModels = [customModel] });

        using var provider = services.BuildServiceProvider();
        var catalog = provider.GetRequiredService<IVKAIModelCatalog>();
        var store = provider.GetRequiredService<IVKAIModelCatalogStore>();

        // Assert
        catalog.Should().BeOfType<DefaultAIModelCatalog>();
        store.Should().BeOfType<InMemoryAIModelCatalogStore>();
        catalog.GetAIModelMetadata(VKAIProviderType.Custom, "enterprise-local-70b").Should().Be(customModel);
    }
}
