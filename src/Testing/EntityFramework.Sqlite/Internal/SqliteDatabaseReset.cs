using Microsoft.Data.Sqlite;

namespace VK.Blocks.Testing.EntityFramework.Sqlite.Internal;

/// <summary>
/// Reset strategy for SQLite in-memory databases by executing DELETE FROM on all user tables.
/// </summary>
internal sealed class SqliteDatabaseReset : IVKDatabaseReset
{
    private readonly SqliteConnection _connection;

    public SqliteDatabaseReset(SqliteConnection connection)
    {
        _connection = connection;
    }

    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        if (_connection.State != System.Data.ConnectionState.Open)
        {
            await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        using var command = _connection.CreateCommand();
        command.CommandText = @"
            SELECT name FROM sqlite_master 
            WHERE type='table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '__EFMigrationsHistory';";

        var tables = new List<string>();
        using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                tables.Add(reader.GetString(0));
            }
        }

        if (tables.Count == 0) return;

        using var disableKeys = _connection.CreateCommand();
        disableKeys.CommandText = "PRAGMA foreign_keys = OFF;";
        await disableKeys.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            using var transaction = _connection.BeginTransaction();
            foreach (var table in tables)
            {
                using var deleteCmd = _connection.CreateCommand();
                deleteCmd.Transaction = transaction;
                deleteCmd.CommandText = $"DELETE FROM \"{table}\";";
                await deleteCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            // Also reset sqlite_sequence if it exists
            using var checkSeqCmd = _connection.CreateCommand();
            checkSeqCmd.Transaction = transaction;
            checkSeqCmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='sqlite_sequence';";
            var hasSeq = Convert.ToInt64(await checkSeqCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) > 0;
            if (hasSeq)
            {
                using var resetSeqCmd = _connection.CreateCommand();
                resetSeqCmd.Transaction = transaction;
                resetSeqCmd.CommandText = "DELETE FROM sqlite_sequence;";
                await resetSeqCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            using var enableKeys = _connection.CreateCommand();
            enableKeys.CommandText = "PRAGMA foreign_keys = ON;";
            await enableKeys.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}

