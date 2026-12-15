using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.Persistence;

namespace VK.Blocks.AI.Synapse.EFCore.Connection.Internal;

/// <summary>
/// EF Core implementation of <see cref="IVKAIConnectionStore"/> using <see cref="IServiceScopeFactory"/>
/// so it can be safely consumed from Singleton routing pipelines without capturing a scoped <see cref="DbContext"/>.
/// </summary>
// [AP.01] [CS.01] [CS.03] [CS.04] [CS.07] [AP.06]
[VKTrace("synapse.efcore.connection_store")]
internal sealed class AIConnectionStore(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<AIConnectionStore> logger) : IVKAIConnectionStore
{
    private readonly IServiceScopeFactory _scopeFactory = VKGuard.NotNull(scopeFactory);
    private readonly TimeProvider _timeProvider = VKGuard.NotNull(timeProvider);
    private readonly ILogger<AIConnectionStore> _logger = VKGuard.NotNull(logger);

    public async Task<VKResult<IEnumerable<VKAIConnection>>> GetConnectionListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var startTimestamp = _timeProvider.GetTimestamp();
        using var scope = _scopeFactory.CreateScope();

        var tenantContext = scope.ServiceProvider.GetRequiredService<IVKTenantContext>();
        if (!tenantContext.IsResolved)
        {
            return VKResult.Success<IEnumerable<VKAIConnection>>([]);
        }

        try
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<DbContext>();
            var entities = await dbContext.Set<VKAIConnectionEntity>()
                .AsNoTracking()
                .OrderByDescending(e => e.IsDefault)
                .ThenByDescending(e => e.UpdatedAt ?? e.CreatedAt)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            int defaultCount = entities.Count(e => e.IsDefault);
            if (defaultCount > 1)
            {
                _logger.LogMultipleDefaultConnections(defaultCount);
            }

            var list = new List<VKAIConnection>(entities.Count);
            foreach (var entity in entities)
            {
                if (!TryMapToDomain(entity, out var connection))
                {
                    _logger.LogInvalidConnectionProvider(entity.Id, entity.Provider);
                    ConnectionDiagnostics.RecordConnectionOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "GetConnectionList", false);
                    ConnectionDiagnostics.RecordConnectionError("GetConnectionList");
                    return VKResult.Failure<IEnumerable<VKAIConnection>>(VKAISynapseErrors.InvalidConfiguration);
                }

                list.Add(connection);
            }

            ConnectionDiagnostics.RecordConnectionOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "GetConnectionList", true);
            return VKResult.Success<IEnumerable<VKAIConnection>>(list);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            ConnectionDiagnostics.RecordConnectionOperation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, "GetConnectionList", false);
            ConnectionDiagnostics.RecordConnectionError("GetConnectionList");
            _logger.LogGetConnectionListError(ex);
            return VKResult.Failure<IEnumerable<VKAIConnection>>(VKPersistenceErrors.Database.ExecutionFailed);
        }
    }

    private static bool TryMapToDomain(VKAIConnectionEntity entity, out VKAIConnection connection)
    {
        if (string.IsNullOrWhiteSpace(entity.Provider) ||
            !Enum.TryParse<VKAIProviderType>(entity.Provider.Trim(), ignoreCase: true, out var providerType) ||
            !Enum.IsDefined(providerType))
        {
            connection = null!;
            return false;
        }

        var tags = entity.IsDefault
            ? new Dictionary<string, string> { ["isDefault"] = "true" }
            : new Dictionary<string, string>();

        connection = new VKAIConnection
        {
            Id = entity.Id.ToString(),
            Name = entity.Name,
            Provider = providerType,
            ModelId = string.IsNullOrWhiteSpace(entity.ModelId) ? null : entity.ModelId.Trim(),
            DeploymentName = string.IsNullOrWhiteSpace(entity.DeploymentName) ? null : entity.DeploymentName.Trim(),
            Endpoint = string.IsNullOrWhiteSpace(entity.Endpoint) ? null : entity.Endpoint.Trim(),
            Region = string.IsNullOrWhiteSpace(entity.Region) ? null : entity.Region.Trim(),
            CredentialRef = !string.IsNullOrWhiteSpace(entity.ApiKey)
                ? $"{VKAISynapseCredentialConstants.DatabaseCredentialPrefix}{entity.Id}"
                : null,
            Origin = entity.Origin,
            QuotaPolicyName = string.IsNullOrWhiteSpace(entity.QuotaPolicyName) ? null : entity.QuotaPolicyName.Trim(),
            Tags = tags,
            Enabled = entity.Enabled,
            MaxConcurrency = entity.MaxConcurrency,
            RpmLimit = entity.RpmLimit,
            TpmLimit = entity.TpmLimit
        };
        return true;
    }
}
