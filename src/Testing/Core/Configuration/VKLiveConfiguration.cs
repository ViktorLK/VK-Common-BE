using Microsoft.Extensions.Configuration;
using VK.Blocks.Core;
using Xunit.Sdk;

namespace VK.Blocks.Testing;

/// <summary>
/// Layered configuration loader for live smoke tests combining tracked defaults,
/// gitignored local JSON overrides, optional custom sources, and CI environment variables.
/// </summary>
public sealed class VKLiveConfiguration
{
    /// <summary>
    /// Initializes a new instance of the <see cref="VKLiveConfiguration"/> class.
    /// </summary>
    /// <param name="root">The built configuration root.</param>
    public VKLiveConfiguration(IConfiguration root)
    {
        Root = VKGuard.NotNull(root);
    }

    /// <summary>
    /// Gets the underlying <see cref="IConfiguration"/> root.
    /// </summary>
    public IConfiguration Root { get; }

    /// <summary>
    /// Loads layered live test configuration in ascending precedence:
    /// <c>appsettings.json</c> -&gt; <c>{filePrefix}.json</c> -&gt; <c>{filePrefix}.Local.json</c> (gitignored)
    /// -&gt; optional <paramref name="configure"/> -&gt; environment variables (highest priority for CI pipelines).
    /// </summary>
    public static VKLiveConfiguration Load(
        string? basePath = null,
        string filePrefix = "appsettings.LiveSmoke",
        Action<IConfigurationBuilder>? configure = null)
    {
        VKGuard.NotNullOrWhiteSpace(filePrefix);

        var builder = new ConfigurationBuilder()
            .SetBasePath(basePath ?? AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .AddJsonFile($"{filePrefix}.json", optional: true, reloadOnChange: false)
            .AddJsonFile($"{filePrefix}.Local.json", optional: true, reloadOnChange: false);

        configure?.Invoke(builder);

        builder.AddEnvironmentVariables();
        return new VKLiveConfiguration(builder.Build());
    }

    /// <summary>
    /// Gets a required configuration value by <paramref name="configKey"/> (or optional <paramref name="envVarFallback"/>),
    /// failing the test loudly via <see cref="XunitException"/> if missing.
    /// </summary>
    public string Require(string configKey, string? envVarFallback = null)
    {
        VKGuard.NotNullOrWhiteSpace(configKey);

        var value = GetOptional(configKey, envVarFallback);
        if (value is not null)
        {
            return value;
        }

        var envStyleKey = configKey.Replace(":", "__", StringComparison.Ordinal);
        var fallbackHint = string.IsNullOrWhiteSpace(envVarFallback)
            ? string.Empty
            : $" or '{envVarFallback}'";

        throw new XunitException(
            $"Required live smoke setting '{configKey}' is not configured. " +
            $"Set it in gitignored 'appsettings.LiveSmoke.Local.json' or pass environment variable '{envStyleKey}'{fallbackHint} (e.g. via Azure DevOps Pipeline env:).");
    }

    /// <summary>
    /// Gets an optional configuration value by <paramref name="configKey"/> (or optional <paramref name="envVarFallback"/>).
    /// </summary>
    public string? GetOptional(string configKey, string? envVarFallback = null)
    {
        VKGuard.NotNullOrWhiteSpace(configKey);

        var value = Root[configKey];
        if (!string.IsNullOrWhiteSpace(value))
        {
            return value.Trim();
        }

        if (!string.IsNullOrWhiteSpace(envVarFallback))
        {
            var fallback = Root[envVarFallback];
            if (!string.IsNullOrWhiteSpace(fallback))
            {
                return fallback.Trim();
            }
        }

        return null;
    }
}
