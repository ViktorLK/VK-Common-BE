using Respawn;

namespace VK.Blocks.Testing.EntityFramework.SqlServer.Internal;

/// <summary>
/// Respawn-based database reset for SQL Server.
/// </summary>
internal sealed class RespawnDatabaseReset : IVKDatabaseReset
{
    private readonly Respawner _respawner;
    private readonly string _connectionString;

    private RespawnDatabaseReset(Respawner respawner, string connectionString)
    {
        _respawner = respawner;
        _connectionString = connectionString;
    }

    public static async Task<RespawnDatabaseReset> CreateAsync(
        string connectionString,
        RespawnerOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            SchemasToInclude = ["dbo"],
            TablesToIgnore = [new Respawn.Graph.Table("__EFMigrationsHistory")]
        };

        var respawner = await Respawner.CreateAsync(connectionString, options).ConfigureAwait(false);
        return new RespawnDatabaseReset(respawner, connectionString);
    }

    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        await _respawner.ResetAsync(_connectionString).ConfigureAwait(false);
    }
}

