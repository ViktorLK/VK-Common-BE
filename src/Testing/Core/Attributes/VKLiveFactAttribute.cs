using Xunit;

namespace VK.Blocks.Testing;

/// <summary>
/// Opt-in xUnit <see cref="FactAttribute"/> for live wire smoke tests that skips execution
/// unless all specified environment variables are populated, or fails if <c>VK_REQUIRE_LIVE_TESTS=true</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class VKLiveFactAttribute : FactAttribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="VKLiveFactAttribute"/> class.
    /// </summary>
    /// <param name="requiredEnvironmentVariables">Environment variable names required to run this test.</param>
    public VKLiveFactAttribute(params string[] requiredEnvironmentVariables)
    {
        var requireLive = Environment.GetEnvironmentVariable("VK_REQUIRE_LIVE_TESTS");
        if (string.Equals(requireLive, "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(requireLive, "1", StringComparison.Ordinal))
        {
            return;
        }

        if (requiredEnvironmentVariables is null || requiredEnvironmentVariables.Length == 0)
        {
            return;
        }

        var missing = requiredEnvironmentVariables
            .Where(static name => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name)))
            .ToArray();

        if (missing.Length > 0)
        {
            Skip = $"Opt-in live smoke test skipped: set environment variable(s) {string.Join(", ", missing)} to execute.";
        }
    }
}
