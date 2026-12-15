using System;
using System.Collections.Generic;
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
    private readonly string _platformCredentialPrefix;
    private readonly HashSet<string> _allowedPlatformRefs;

    public ConfigurationAICredentialResolver(
        IConfiguration configuration,
        VKSecurityOptions options)
    {
        _configuration = VKGuard.NotNull(configuration);
        VKGuard.NotNull(options);
        _platformCredentialPrefix = options.PlatformCredentialPrefix.Trim();
        _allowedPlatformRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (options.AllowedPlatformCredentialRefs is { Count: > 0 })
        {
            foreach (var credentialRef in options.AllowedPlatformCredentialRefs)
            {
                if (!string.IsNullOrWhiteSpace(credentialRef))
                {
                    _allowedPlatformRefs.Add(credentialRef.Trim());
                }
            }
        }
    }

    public ValueTask<VKResult<VKSensitiveString>> ResolveAsync(
        VKAIScopeKey scopeKey,
        string credentialRef,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = scopeKey;

        if (string.IsNullOrWhiteSpace(credentialRef))
        {
            return ValueTask.FromResult(VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.UnauthorizedConnection));
        }

        string trimmedRef = credentialRef.Trim();
        if (!trimmedRef.StartsWith(_platformCredentialPrefix, StringComparison.OrdinalIgnoreCase) ||
            !_allowedPlatformRefs.Contains(trimmedRef))
        {
            return ValueTask.FromResult(VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.UnauthorizedConnection));
        }

        string subKey = trimmedRef[_platformCredentialPrefix.Length..];
        if (!TryNormalizeCredentialKey(subKey, out string normalizedKey))
        {
            return ValueTask.FromResult(VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.UnauthorizedConnection));
        }

        // [SYN-11] Restrict credential lookups strictly to allowlisted platform references under AI:Credentials.
        string? secret = _configuration[$"{CredentialsPrefix}{normalizedKey}"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            return ValueTask.FromResult(VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.PlatformServiceUnavailable));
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
