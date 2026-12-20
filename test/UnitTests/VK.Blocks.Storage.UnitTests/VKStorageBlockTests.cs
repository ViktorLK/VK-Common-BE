using System.Collections.Generic;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VK.Blocks.Core;
using VK.Blocks.Storage;

namespace VK.Blocks.Storage.UnitTests;

public sealed class VKStorageBlockTests
{
    private static IServiceCollection CreateServicesWithCore(IConfiguration? configuration = null)
    {
        var services = new ServiceCollection();
        var config = configuration ?? new ConfigurationBuilder().Build();
        services.AddVKCoreBlock(config);
        return services;
    }

    [Fact]
    public void AddVKStorageBlock_RegistersRequiredServices()
    {
        // Arrange
        var configuration = new ConfigurationBuilder().Build();
        var services = CreateServicesWithCore(configuration);

        // Act
        services.AddVKStorageBlock(configuration);

        // Assert
        services.IsVKBlockRegistered<VKStorageBlock>().Should().BeTrue();
        var provider = services.BuildServiceProvider();
        var validator = provider.GetService<IValidateOptions<VKStorageOptions>>();
        validator.Should().NotBeNull();
    }

    [Fact]
    public void OptionsValidator_WhenOptionsValid_ValidationSucceeds()
    {
        // Arrange
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["VK:Blocks:Storage:MaxFileSizeBytes"] = "1024",
            ["VK:Blocks:Storage:AllowedExtensions:0"] = ".png"
        }).Build();

        var services = CreateServicesWithCore(config);
        services.AddVKStorageBlock(config);
        var provider = services.BuildServiceProvider();
        var validator = provider.GetRequiredService<IValidateOptions<VKStorageOptions>>();

        var options = new VKStorageOptions
        {
            MaxFileSizeBytes = 1024,
            AllowedExtensions = [".png"]
        };

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void OptionsValidator_WhenMaxFileSizeInvalid_ValidationFails()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();
        var services = CreateServicesWithCore(config);
        services.AddVKStorageBlock(config);
        var provider = services.BuildServiceProvider();
        var validator = provider.GetRequiredService<IValidateOptions<VKStorageOptions>>();

        var options = new VKStorageOptions
        {
            MaxFileSizeBytes = 0,
            AllowedExtensions = [".png"]
        };

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("MaxFileSizeBytes must be greater than 0");
    }

    [Fact]
    public void OptionsValidator_WhenAllowedExtensionsEmpty_ValidationFails()
    {
        // Arrange
        var config = new ConfigurationBuilder().Build();
        var services = CreateServicesWithCore(config);
        services.AddVKStorageBlock(config);
        var provider = services.BuildServiceProvider();
        var validator = provider.GetRequiredService<IValidateOptions<VKStorageOptions>>();

        var options = new VKStorageOptions
        {
            MaxFileSizeBytes = 1024,
            AllowedExtensions = []
        };

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("AllowedExtensions must contain at least one extension");
    }
}
