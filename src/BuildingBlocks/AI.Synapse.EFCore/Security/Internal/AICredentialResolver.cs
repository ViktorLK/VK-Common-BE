using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.Persistence;

namespace VK.Blocks.AI.Synapse.EFCore.Security.Internal;

/// <summary>
/// EF Core + ASP.NET Core Data Protection implementation of <see cref="IVKAICredentialResolver"/>.
/// Resolves and unprotects tenant-scoped API keys on demand without caching plaintext secrets in memory.
/// </summary>
// [AP.01] [CS.01] [CS.03] [CS.07] [OR.01]
[VKTrace("synapse.efcore.credential_resolver")]
internal sealed class AICredentialResolver(
    IServiceScopeFactory scopeFactory,
    IDataProtectionProvider dataProtectionProvider,
    TimeProvider timeProvider,
    ILogger<AICredentialResolver> logger) : IVKAICredentialResolver
{
    private readonly IServiceScopeFactory _scopeFactory = VKGuard.NotNull(scopeFactory);
    private readonly IDataProtector _protector = VKGuard.NotNull(dataProtectionProvider).CreateProtector(VKAISynapseCredentialConstants.ProtectorPurpose);
    private readonly TimeProvider _timeProvider = VKGuard.NotNull(timeProvider);
    private readonly ILogger<AICredentialResolver> _logger = VKGuard.NotNull(logger);

    public async ValueTask<VKResult<VKSensitiveString>> ResolveAsync(
        VKAIScopeKey scopeKey,
        string credentialRef,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = scopeKey;

        if (string.IsNullOrWhiteSpace(credentialRef))
        {
            return VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.UnauthorizedConnection);
        }

        string trimmedRef = credentialRef.Trim();
        if (!trimmedRef.StartsWith(VKAISynapseCredentialConstants.DatabaseCredentialPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.UnauthorizedConnection);
        }

        string rawConnectionId = trimmedRef[VKAISynapseCredentialConstants.DatabaseCredentialPrefix.Length..];
        if (!Guid.TryParse(rawConnectionId, out Guid connectionId) || connectionId == Guid.Empty)
        {
            return VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.UnauthorizedConnection);
        }

        var startTimestamp = _timeProvider.GetTimestamp();
        using var scope = _scopeFactory.CreateScope();

        var tenantContext = scope.ServiceProvider.GetRequiredService<IVKTenantContext>();
        if (!tenantContext.IsResolved)
        {
            return VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.UnauthorizedConnection);
        }

        try
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<DbContext>();
            string? protectedKey = await dbContext.Set<VKAIConnectionEntity>()
                .AsNoTracking()
                .Where(e => e.Id == connectionId && e.Enabled)
                .Select(e => e.ApiKey)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(protectedKey))
            {
                SynapseSecurityDiagnostics.RecordCredentialOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "Resolve", false);
                return VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.UnauthorizedConnection);
            }

            string plaintext = _protector.Unprotect(protectedKey);
            if (string.IsNullOrWhiteSpace(plaintext))
            {
                SynapseSecurityDiagnostics.RecordCredentialOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "Resolve", false);
                return VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.UnauthorizedConnection);
            }

            SynapseSecurityDiagnostics.RecordCredentialOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "Resolve", true);
            return VKResult.Success(new VKSensitiveString(plaintext));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (CryptographicException ex)
        {
            SynapseSecurityDiagnostics.RecordCredentialOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "Resolve", false);
            SynapseSecurityDiagnostics.RecordCredentialError("Resolve");
            _logger.LogCredentialUnprotectFailed(ex, connectionId);
            return VKResult.Failure<VKSensitiveString>(VKAISynapseErrors.UnauthorizedConnection);
        }
        catch (Exception ex)
        {
            SynapseSecurityDiagnostics.RecordCredentialOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "Resolve", false);
            SynapseSecurityDiagnostics.RecordCredentialError("Resolve");
            _logger.LogCredentialResolveError(ex, connectionId);
            return VKResult.Failure<VKSensitiveString>(VKPersistenceErrors.Database.ExecutionFailed);
        }
    }
}
