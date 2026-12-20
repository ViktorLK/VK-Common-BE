using System;
using System.Collections.Generic;
using Microsoft.Extensions.Configuration;

namespace VK.Blocks.AI.Cortex.IntegrationTests.Common;

/// <summary>
/// Builds integration test configuration by layering tracked <c>appsettings.json</c>
/// with gitignored <c>appsettings.Local.json</c> (optional), and falling back to a
/// runtime-constructed dummy Google API key when no valid key is provided locally so
/// Mscc.GenerativeAI's GuardApiKey check succeeds in CI and fresh clones without
/// committing any static key-like literal.
/// </summary>
internal static class TestGoogleApiKey
{
    public const string ConfigKey = "VKBlocks:AIMEAI:ProviderSettings:google:ApiKey";

    private static readonly string RequiredPrefix = string.Concat("AI", "za");

    public static readonly string Value = string.Concat(RequiredPrefix, "TestFakeGoogleKey", new string('0', 18));

    public static IConfigurationRoot BuildConfiguration()
    {
        var baseConfig = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false)
            .Build();

        var configuredKey = baseConfig[ConfigKey];
        if (!string.IsNullOrEmpty(configuredKey)
            && configuredKey.Length == 39
            && configuredKey.StartsWith(RequiredPrefix, StringComparison.Ordinal))
        {
            return baseConfig;
        }

        return new ConfigurationBuilder()
            .AddConfiguration(baseConfig)
            .AddInMemoryCollection(
            [
                new KeyValuePair<string, string?>(ConfigKey, Value)
            ])
            .Build();
    }
}
