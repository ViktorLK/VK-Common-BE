using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.EFCore.Capability.Internal;

/// <summary>
/// Resolves per-tenant, per-capability <see cref="VKAIExecutionSettings"/> directly from
/// Synapse EF Core's <see cref="IVKAICapabilityService"/> and <see cref="VKAIConnectionEntity"/>,
/// decrypting stored API keys via ASP.NET Core DataProtection on demand.
/// </summary>
internal sealed partial class SynapseExecutionSettingsResolver(
    IVKAICapabilityService capabilityService,
    DbContext dbContext,
    IDataProtectionProvider dataProtectionProvider,
    ILogger<SynapseExecutionSettingsResolver>? logger = null) : IVKAIExecutionSettingsResolver
{
    private readonly IVKAICapabilityService _capabilityService = VKGuard.NotNull(capabilityService);
    private readonly DbContext _dbContext = VKGuard.NotNull(dbContext);
    private readonly IDataProtector _protector = VKGuard.NotNull(dataProtectionProvider).CreateProtector(VKAISynapseCredentialConstants.ProtectorPurpose);
    private readonly ILogger<SynapseExecutionSettingsResolver>? _logger = logger;

    public async ValueTask<VKAIExecutionSettings?> ResolveAsync(
        VKAICapability capability,
        VKAIProviderType? requestedProvider = null,
        string? requestedModelId = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var resolvedResult = await _capabilityService
            .ResolveRequiredAsync(capability, requestedProvider, requestedModelId, cancellationToken)
            .ConfigureAwait(false);
        if (resolvedResult.IsFailure)
        {
            if (_logger is not null)
            {
                LogDynamicResolutionFailed(_logger, capability, requestedProvider, resolvedResult.FirstError.Code, resolvedResult.FirstError.Description);
            }
            return null;
        }

        var binding = resolvedResult.Value;
        if (!binding.ConnectionId.HasValue)
        {
            // Resolved from static configuration; let the execution engine use its static client path.
            return null;
        }

        var entity = await _dbContext.Set<VKAIConnectionEntity>()
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == binding.ConnectionId.Value && c.Enabled, cancellationToken)
            .ConfigureAwait(false);
        if (entity is null)
        {
            if (_logger is not null)
            {
                LogBoundConnectionNotFound(_logger, capability, binding.ConnectionId.Value);
            }
            return null;
        }

        VKAIProviderType? provider = null;
        if (!string.IsNullOrWhiteSpace(entity.Provider) &&
            Enum.TryParse<VKAIProviderType>(entity.Provider, ignoreCase: true, out var parsedProvider) &&
            Enum.IsDefined(parsedProvider))
        {
            provider = parsedProvider;
        }
        else
        {
            provider = binding.Provider;
        }

        if (!provider.HasValue)
        {
            return null;
        }

        VKSensitiveString? apiKey = null;
        if (!string.IsNullOrWhiteSpace(entity.ApiKey))
        {
            try
            {
                var plaintext = _protector.Unprotect(entity.ApiKey);
                if (!string.IsNullOrWhiteSpace(plaintext))
                {
                    apiKey = new VKSensitiveString(plaintext);
                }
            }
            catch (CryptographicException)
            {
                throw new UnauthorizedAccessException("Failed to decrypt stored API key for the selected AI connection.");
            }
        }

        var effectiveModelId = !string.IsNullOrWhiteSpace(requestedModelId)
            ? requestedModelId.Trim()
            : (!string.IsNullOrWhiteSpace(binding.ModelId)
                ? binding.ModelId.Trim()
                : (string.IsNullOrWhiteSpace(entity.ModelId) ? null : entity.ModelId.Trim()));

        var endpoint = string.IsNullOrWhiteSpace(entity.Endpoint) ? null : entity.Endpoint.Trim();

        return new VKAIExecutionSettings
        {
            Provider = provider.Value,
            ApiKey = apiKey,
            Endpoint = endpoint,
            ModelId = effectiveModelId,
            Voice = binding.Voice
        };
    }

    [LoggerMessage(
        EventId = 8101,
        Level = LogLevel.Warning,
        Message = "Dynamic AI execution settings resolution failed for capability '{Capability}' (requestedProvider='{RequestedProvider}'): [{ErrorCode}] {ErrorDescription}")]
    private static partial void LogDynamicResolutionFailed(
        ILogger logger,
        VKAICapability capability,
        VKAIProviderType? requestedProvider,
        string errorCode,
        string errorDescription);

    [LoggerMessage(
        EventId = 8102,
        Level = LogLevel.Warning,
        Message = "Dynamic AI execution settings resolution could not load enabled connection '{ConnectionId}' for capability '{Capability}'.")]
    private static partial void LogBoundConnectionNotFound(
        ILogger logger,
        VKAICapability capability,
        Guid connectionId);
}
