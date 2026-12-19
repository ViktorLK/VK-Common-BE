using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VK.Blocks.AI.Prompting.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Prompting.Internal;

public sealed class PromptProvidersTests : VKUnitTestBase
{
    private static FilePromptProvider CreateSut(string baseDirectory) => new(baseDirectory);

    private static EmbeddedPromptProvider CreateEmbeddedProviderSut(Assembly assembly, string baseNamespace) =>
        new(assembly, baseNamespace);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void FilePromptProvider_NullOrWhitespaceBaseDirectory_ThrowsArgumentException(string? invalidDirectory)
    {
        // Arrange & Act
        var act = () => CreateSut(invalidDirectory!);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task FilePromptProvider_GetPromptAsync_UnversionedFileExists_ReturnsTemplate()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"vk-prompt-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            await File.WriteAllTextAsync(Path.Combine(tempDir, "welcome.txt"), "Welcome {{User}}");
            var sut = CreateSut(tempDir);

            // Act
            var result = await sut.GetPromptAsync("welcome");

            // Assert
            result.Should().BeSuccess();
            result.Value.Id.Should().Be("welcome");
            result.Value.Version.Should().Be("1.0");
            result.Value.Text.Should().Be("Welcome {{User}}");
            result.Value.Role.Should().Be(VKChatRole.System);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task FilePromptProvider_GetPromptAsync_VersionedFileExists_ReturnsVersionedTemplate()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"vk-prompt-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            await File.WriteAllTextAsync(Path.Combine(tempDir, "welcome_v2.1.txt"), "Versioned prompt");
            var sut = CreateSut(tempDir);

            // Act
            var result = await sut.GetPromptAsync("welcome", "2.1");

            // Assert
            result.Should().BeSuccess();
            result.Value.Id.Should().Be("welcome");
            result.Value.Version.Should().Be("2.1");
            result.Value.Text.Should().Be("Versioned prompt");
            result.Value.Role.Should().Be(VKChatRole.System);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task FilePromptProvider_GetPromptAsync_FileMissing_ReturnsPromptNotFoundFailure()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"vk-prompt-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var sut = CreateSut(tempDir);

            // Act
            var result = await sut.GetPromptAsync("missing-prompt");

            // Assert
            result.Should().BeFailure("Prompt.NotFound");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task FilePromptProvider_GetPromptAsync_NullOrWhitespacePromptId_ThrowsArgumentException(string? invalidPromptId)
    {
        // Arrange
        var sut = CreateSut(Path.GetTempPath());

        // Act
        var act = async () => await sut.GetPromptAsync(invalidPromptId!);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public void EmbeddedPromptProvider_NullAssembly_ThrowsArgumentNullException()
    {
        // Arrange & Act
        var act = () => CreateEmbeddedProviderSut(null!, "VK.Blocks.AI.Prompts");

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmbeddedPromptProvider_NullOrWhitespaceNamespace_ThrowsArgumentException(string? invalidNamespace)
    {
        // Arrange & Act
        var act = () => CreateEmbeddedProviderSut(typeof(PromptProvidersTests).Assembly, invalidNamespace!);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task EmbeddedPromptProvider_GetPromptAsync_MissingResource_ReturnsPromptNotFoundFailure()
    {
        // Arrange
        var sut = CreateEmbeddedProviderSut(typeof(PromptProvidersTests).Assembly, "VK.Blocks.AI.NonExistentPrompts");

        // Act
        var result = await sut.GetPromptAsync("does-not-exist");

        // Assert
        result.Should().BeFailure("Prompt.NotFound");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EmbeddedPromptProvider_GetPromptAsync_NullOrWhitespacePromptId_ThrowsArgumentException(string? invalidPromptId)
    {
        // Arrange
        var sut = CreateEmbeddedProviderSut(typeof(PromptProvidersTests).Assembly, "VK.Blocks.AI.Prompts");

        // Act
        var act = async () => await sut.GetPromptAsync(invalidPromptId!);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public void PromptingFeature_AddVKPromptingWithFileAndEmbeddedOptions_RegistersEngineRegistryAndProviders()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddVKBlockMarker<VKCoreBlock>();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["VKBlocks:AI:Enabled"] = "true"
            })
            .Build();

        var tempDir = Path.Combine(Path.GetTempPath(), $"vk-prompt-di-{Guid.NewGuid():N}");

        // Act
        services.AddVKAIBlock(configuration)
            .AddVKPrompting(options => options with
            {
                Enabled = true,
                BaseDirectory = tempDir,
                EmbeddedPromptAssembly = typeof(PromptProvidersTests).Assembly,
                EmbeddedPromptNamespace = "VK.Blocks.AI.UnitTests.Prompts"
            });

        using var provider = services.BuildServiceProvider();
        var optionsValue = provider.GetRequiredService<IOptions<VKPromptingOptions>>().Value;
        var templateEngine = provider.GetService<IVKPromptTemplateEngine>();
        var promptRegistry = provider.GetService<IVKPromptRegistry>();
        var promptProviders = provider.GetServices<IVKPromptProvider>().ToList();

        // Assert
        optionsValue.BaseDirectory.Should().Be(tempDir);
        optionsValue.EmbeddedPromptNamespace.Should().Be("VK.Blocks.AI.UnitTests.Prompts");
        templateEngine.Should().BeOfType<BasicPromptTemplateEngine>();
        promptRegistry.Should().BeOfType<DefaultPromptRegistry>();
        promptProviders.Should().Contain(p => p is FilePromptProvider);
        promptProviders.Should().Contain(p => p is EmbeddedPromptProvider);
    }

    [Fact]
    public void PromptingFeature_AddVKPromptingWithDefaultOptions_RegistersEngineAndRegistryWithoutProviders()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddVKBlockMarker<VKCoreBlock>();

        var configuration = new ConfigurationBuilder().Build();

        // Act
        services.AddVKAIBlock(configuration)
            .AddVKPrompting();

        using var provider = services.BuildServiceProvider();
        var templateEngine = provider.GetService<IVKPromptTemplateEngine>();
        var promptRegistry = provider.GetService<IVKPromptRegistry>();
        var promptProviders = provider.GetServices<IVKPromptProvider>().ToList();

        // Assert
        templateEngine.Should().BeOfType<BasicPromptTemplateEngine>();
        promptRegistry.Should().BeOfType<DefaultPromptRegistry>();
        promptProviders.Should().BeEmpty();
    }

    [Fact]
    public void PromptingFeature_AddVKPromptingWhenDisabled_DoesNotRegisterPromptingServices()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddVKBlockMarker<VKCoreBlock>();

        var configuration = new ConfigurationBuilder().Build();

        // Act
        services.AddVKAIBlock(configuration)
            .AddVKPrompting(options => options with
            {
                Enabled = false,
                BaseDirectory = Path.GetTempPath()
            });

        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetService<IVKPromptTemplateEngine>().Should().BeNull();
        provider.GetService<IVKPromptRegistry>().Should().BeNull();
        provider.GetServices<IVKPromptProvider>().Should().BeEmpty();
    }
}
