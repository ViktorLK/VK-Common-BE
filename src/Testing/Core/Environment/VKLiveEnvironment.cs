using VK.Blocks.Core;
using Xunit.Sdk;

namespace VK.Blocks.Testing;

/// <summary>
/// Environment variable helpers for live smoke tests that must fail loudly when credentials are missing.
/// </summary>
public static class VKLiveEnvironment
{
    /// <summary>
    /// Gets a required environment variable for a live smoke test, failing the test if it is missing or whitespace.
    /// </summary>
    /// <param name="variableName">The environment variable name.</param>
    /// <returns>The trimmed non-empty value.</returns>
    public static string Require(string variableName)
    {
        VKGuard.NotNullOrWhiteSpace(variableName);

        var value = Environment.GetEnvironmentVariable(variableName);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new XunitException($"Required live smoke environment variable '{variableName}' is not set.");
        }

        return value.Trim();
    }

    /// <summary>
    /// Gets an optional environment variable, returning <see langword="null"/> when unset or whitespace.
    /// </summary>
    /// <param name="variableName">The environment variable name.</param>
    /// <returns>The trimmed value if set; otherwise <see langword="null"/>.</returns>
    public static string? GetOptional(string variableName)
    {
        VKGuard.NotNullOrWhiteSpace(variableName);

        var value = Environment.GetEnvironmentVariable(variableName);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
