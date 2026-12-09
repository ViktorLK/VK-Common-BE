using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.Security.Internal;

// [AP.01] sealed
internal sealed class ConfigurationAICredentialResolver : IVKAICredentialResolver
{
    private const string CredentialsPrefix = "AI:Credentials:";

    private readonly IConfiguration _configuration;

    public ConfigurationAICredentialResolver(IConfiguration configuration)
    {
        _configuration = VKGuard.NotNull(configuration);
    }

    public ValueTask<VKResult<VKSensitiveString>> ResolveAsync(
        VKAIScopeKey scopeKey,
        string credentialRef,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = scopeKey;

        if (!TryNormalizeCredentialKey(credentialRef, out string normalizedKey))
        {
            return ValueTask.FromResult(VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.UnauthorizedConnection));
        }

        // [SYN-11] Restrict credential lookups strictly to the AI:Credentials section (never root configuration).
        string? secret = _configuration[$"{CredentialsPrefix}{normalizedKey}"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            return ValueTask.FromResult(VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.UnauthorizedConnection));
        }

        return ValueTask.FromResult(VKResult.Success(new VKSensitiveString(secret)));
    }

    private static bool TryNormalizeCredentialKey(string? credentialRef, out string normalizedKey)
    {
        normalizedKey = string.Empty;
        if (string.IsNullOrWhiteSpace(credentialRef))
        {
            return false;
        }

        string trimmed = credentialRef.Trim();
        if (trimmed.Contains("..", StringComparison.Ordinal) ||
            trimmed.StartsWith(':') ||
            trimmed.EndsWith(':'))
        {
            return false;
        }

        string subKey = trimmed.StartsWith(CredentialsPrefix, StringComparison.OrdinalIgnoreCase)
            ? trimmed[CredentialsPrefix.Length..]
            : trimmed;

        if (string.IsNullOrWhiteSpace(subKey) || subKey.Contains("::", StringComparison.Ordinal))
        {
            return false;
        }

        normalizedKey = subKey;
        return true;
    }
}
