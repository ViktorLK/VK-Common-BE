using System;
using System.Collections.Generic;
using VK.Blocks.AI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse;

/// <summary>
/// Error constants for the AI.Synapse building block.
/// </summary>
// [CS.01]
public static class VKAISynapseErrors
{
    public static readonly VKError NoAvailableProvider = new("AISynapse.NoAvailableProvider", "No healthy AI provider is currently available to service the request.");
    public static readonly VKError NoConnectionConfigured = new("AISynapse.NoConnectionConfigured", "No AI connection is configured for the active tenant.", VKErrorType.NotFound);
    public static readonly VKError ProviderNotFound = new("AISynapse.ProviderNotFound", "The specified AI connection or provider was not found.");
    public static readonly VKError RateLimitExceeded = VKError.TooManyRequests("AISynapse.RateLimitExceeded", "AI Synapse rate limit or concurrent capacity exceeded for this connection.");
    public static readonly VKError QuotaExceeded = VKError.TooManyRequests("AISynapse.QuotaExceeded", "The tenant token budget or quota has been exhausted.");
    public static readonly VKError PlatformQuotaPolicyRequired = new("AISynapse.Security.PlatformQuotaPolicyRequired", "Platform-managed AI connections must bind an explicit quota policy.", VKErrorType.Validation);
    public static readonly VKError ManagedConnectionReadOnly = new("AISynapse.Security.ManagedConnectionReadOnly", "Platform-managed AI connections are read-only and cannot be modified or deleted by tenants.", VKErrorType.Forbidden);
    public static readonly VKError PlatformServiceUnavailable = VKError.Failure("AISynapse.PlatformServiceUnavailable", "The platform-managed AI service is temporarily unavailable.");
    public static readonly VKError CapabilityMismatchOnDowngrade = VKError.Failure("AISynapse.CapabilityMismatchOnDowngrade", "The downgraded AI profile or candidate does not satisfy the required model capabilities.");
    public static readonly VKError AllProvidersFailed = new("AISynapse.AllProvidersFailed", "All candidate AI providers failed during execution and fallback.");
    public static readonly VKError InvalidConfiguration = new("AISynapse.InvalidConfiguration", "The AI Synapse connection configuration is invalid.");
    public static readonly VKError InvalidEndpoint = new("AISynapse.Security.InvalidEndpoint", "The requested AI endpoint is invalid or malformed.", VKErrorType.Validation);
    public static readonly VKError UnauthorizedConnection = new("AISynapse.Security.Unauthorized", "The target AI endpoint or BYOK credential is not authorized for this tenant.", VKErrorType.Unauthorized);
    public static readonly VKError FallbackFailed = new("AISynapse.FallbackFailed", "Primary and fallback AI actions failed.");
    public static readonly VKError RetryExhausted = new("AISynapse.RetryExhausted", "AI rate-limit retry attempts exhausted.");
    public static readonly VKError EngineNotRegistered = new("AISynapse.EngineNotRegistered", "No Keyed IVKChatEngine registered for the specified provider.");

    /// <summary>
    /// Creates a rate-limit exceeded error optionally enriched with <see cref="VKAIErrors.RetryAfterMsMetadataKey"/> metadata.
    /// </summary>
    public static VKError CreateRateLimitExceeded(TimeSpan? retryAfter = null) =>
        WithRetryAfter(RateLimitExceeded, retryAfter);

    /// <summary>
    /// Creates a quota exceeded error optionally enriched with <see cref="VKAIErrors.RetryAfterMsMetadataKey"/> metadata.
    /// </summary>
    public static VKError CreateQuotaExceeded(TimeSpan? retryAfter = null) =>
        WithRetryAfter(QuotaExceeded, retryAfter);

    /// <summary>
    /// Creates a fallback failed error without leaking internal exception details.
    /// </summary>
    public static VKError CreateFallbackFailed() => FallbackFailed;

    /// <summary>
    /// Creates a validation error indicating that a required AI capability slot is not configured or disabled.
    /// </summary>
    public static VKError CreateCapabilityNotConfigured(string capability, string? reason = null) =>
        VKError.Validation("AISynapse.CapabilityNotConfigured", reason ?? $"AI capability '{capability}' is not configured.");

    /// <summary>
    /// Creates a validation error indicating that the chosen provider does not support the requested capability slot.
    /// </summary>
    public static VKError CreateUnsupportedCapability(VKAIProviderType provider, string capability) =>
        VKError.Validation("AISynapse.UnsupportedCapability", $"Provider '{provider}' does not support capability '{capability}'.");

    /// <summary>
    /// Creates a validation error indicating that a stored connection has an invalid or missing provider.
    /// </summary>
    public static VKError CreateInvalidConnectionProvider(string connectionName) =>
        VKError.Validation("AISynapse.InvalidProvider", $"Connection '{connectionName}' does not have a valid AI provider.");

    /// <summary>
    /// Creates a retry exhausted error with detailed message.
    /// </summary>
    public static VKError CreateRetryExhausted(string? message) =>
        new("AISynapse.RetryExhausted", message ?? "AI rate-limit retry attempts exhausted.");

    private static VKError WithRetryAfter(VKError baseError, TimeSpan? retryAfter)
    {
        if (retryAfter is { } ra && ra > TimeSpan.Zero)
        {
            return baseError.WithMetadata(new Dictionary<string, object>
            {
                [VKAIErrors.RetryAfterMsMetadataKey] = ra.TotalMilliseconds
            });
        }

        return baseError;
    }
}
