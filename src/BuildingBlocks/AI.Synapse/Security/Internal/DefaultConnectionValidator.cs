using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.Security.Internal;

/// <summary>
/// Default allowlist-based connection validator for SSRF and BYOK guardrails.
/// </summary>
internal sealed class DefaultConnectionValidator : IVKConnectionValidator
{
    private readonly HashSet<string> _endpointAllowlist = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _byokAllowlist = new(StringComparer.Ordinal);
    private readonly HashSet<string> _platformCredentialAllowlist = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _platformCredentialPrefix;

    public DefaultConnectionValidator(VKSecurityOptions options)
    {
        VKGuard.NotNull(options);
        _platformCredentialPrefix = options.PlatformCredentialPrefix.Trim();

        if (options.AllowedEndpoints is { Count: > 0 })
        {
            foreach (var endpoint in options.AllowedEndpoints)
            {
                if (!string.IsNullOrWhiteSpace(endpoint))
                {
                    _endpointAllowlist.Add(endpoint.Trim());
                }
            }
        }

        if (options.AllowedByokKeys is { Count: > 0 })
        {
            foreach (var key in options.AllowedByokKeys)
            {
                if (!string.IsNullOrWhiteSpace(key))
                {
                    _byokAllowlist.Add(key);
                }
            }
        }

        if (options.AllowedPlatformCredentialRefs is { Count: > 0 })
        {
            foreach (var credentialRef in options.AllowedPlatformCredentialRefs)
            {
                if (!string.IsNullOrWhiteSpace(credentialRef))
                {
                    _platformCredentialAllowlist.Add(credentialRef.Trim());
                }
            }
        }
    }

    public VKResult ValidateEndpoint(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return VKResult.Success(); // Null means use default
        }

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return VKResult.Failure(VKAISynapseErrors.InvalidEndpoint);
        }

        if (IsRestrictedHost(uri) && !_endpointAllowlist.Contains(endpoint.Trim()))
        {
            return VKResult.Failure(VKAISynapseErrors.UnauthorizedConnection);
        }

        return VKResult.Success();
    }

    public VKResult ValidateApiKey(VKSensitiveString? apiKey)
    {
        if (apiKey is null || apiKey.Value.IsEmpty || string.IsNullOrWhiteSpace(apiKey.Value.Reveal()))
        {
            return VKResult.Success(); // Null means use default Key
        }

        // If BYOK restrictions are configured, check membership
        if (_byokAllowlist.Count > 0 && !_byokAllowlist.Contains(apiKey.Value.Reveal()))
        {
            return VKResult.Failure(VKAISynapseErrors.UnauthorizedConnection);
        }

        return VKResult.Success();
    }

    public VKResult ValidateConnectionOriginAndCredential(VKAIConnection connection)
    {
        VKGuard.NotNull(connection);

        string? trimmedRef = string.IsNullOrWhiteSpace(connection.CredentialRef)
            ? null
            : connection.CredentialRef.Trim();

        if (connection.Origin == VKAIConnectionOrigin.Tenant)
        {
            if (trimmedRef is not null &&
                trimmedRef.StartsWith(_platformCredentialPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return VKResult.Failure(VKAISynapseErrors.UnauthorizedConnection);
            }

            return VKResult.Success();
        }

        // Platform-managed connections MUST use an allowlisted platform credential reference
        // and bind an explicit quota policy.
        if (trimmedRef is null ||
            !trimmedRef.StartsWith(_platformCredentialPrefix, StringComparison.OrdinalIgnoreCase) ||
            !_platformCredentialAllowlist.Contains(trimmedRef))
        {
            return VKResult.Failure(VKAISynapseErrors.UnauthorizedConnection);
        }

        if (string.IsNullOrWhiteSpace(connection.QuotaPolicyName))
        {
            return VKResult.Failure(VKAISynapseErrors.PlatformQuotaPolicyRequired);
        }

        return VKResult.Success();
    }

    public VKResult ValidateConnection(VKAIConnection connection)
    {
        VKGuard.NotNull(connection);

        var endpointResult = ValidateEndpoint(connection.Endpoint);
        if (endpointResult.IsFailure)
        {
            return endpointResult;
        }

        return ValidateConnectionOriginAndCredential(connection);
    }

    private static bool IsRestrictedHost(Uri uri)
    {
        if (uri.IsLoopback)
        {
            return true;
        }

        string host = uri.DnsSafeHost;
        if (string.IsNullOrWhiteSpace(host) ||
            host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!IPAddress.TryParse(host, out var ip))
        {
            return false;
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (IPAddress.IsLoopback(ip) ||
            ip.Equals(IPAddress.Any) ||
            ip.Equals(IPAddress.IPv6Any))
        {
            return true;
        }

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] b = ip.GetAddressBytes();
            return b[0] == 0
                || b[0] == 10
                || (b[0] == 100 && (b[1] & 0xC0) == 64)
                || b[0] == 127
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] is >= 16 and <= 31)
                || (b[0] == 192 && b[1] == 168)
                || b[0] >= 224;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return ip.IsIPv6LinkLocal
                || ip.IsIPv6SiteLocal
                || ip.IsIPv6Multicast
                || ip.IsIPv6Teredo
                || ip.IsIPv6UniqueLocal;
        }

        return false;
    }
}
