using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.CalendarsDomain;
namespace MyShell.CalendarsInfrastructure;

public sealed class SqliteCalendarCatalog(string databasePath) : ICalendarCatalog
{
    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false, DefaultTimeout = 30 }.ToString());
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand(); command.CommandText = "CREATE TABLE IF NOT EXISTS catalog (collection TEXT NOT NULL,id TEXT PRIMARY KEY,version INTEGER NOT NULL,data TEXT NOT NULL)";
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false); return connection;
    }
    public async Task<CatalogSnapshot> ReadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        return await ReadAsync(connection, null, cancellationToken).ConfigureAwait(false);
    }
    public async Task<CatalogResult> ChangeAsync(Func<CatalogSnapshot, CatalogChange> change, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        // BEGIN IMMEDIATE serializes read/validate/write across requests and hosts.
        // Disposal rolls back every incomplete/cancelled transaction.
        using var transaction = connection.BeginTransaction(deferred: false);
        var before = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var result = change(before);
        if (result.Result is CatalogRejected) return result.Result;
        await using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "DELETE FROM catalog"; await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        foreach (var entry in result.Snapshot.Entries)
        {
            command.CommandText = "INSERT INTO catalog(collection,id,version,data) VALUES($collection,$id,$version,$data)";
            command.Parameters.Clear(); command.Parameters.AddWithValue("$collection", entry.Collection); command.Parameters.AddWithValue("$id", entry.Id.ToString()); command.Parameters.AddWithValue("$version", entry.Version.Value); command.Parameters.AddWithValue("$data", JsonSerializer.Serialize(CatalogJson.ToDocument(entry), CatalogJson.Options));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        cancellationToken.ThrowIfCancellationRequested(); await transaction.CommitAsync(cancellationToken).ConfigureAwait(false); return result.Result;
    }
    private static async Task<CatalogSnapshot> ReadAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandText = "SELECT collection,data FROM catalog";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var pending = new List<(string Collection, RecordData Data)>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) pending.Add((reader.GetString(0), JsonSerializer.Deserialize<RecordData>(reader.GetString(1), CatalogJson.Options)!));
        var snapshot = CatalogSnapshot.Empty;
        while (pending.Count > 0)
        {
            var progress = false;
            foreach (var item in pending.ToArray())
            {
                if (CatalogRules.Restore(snapshot, item.Collection, item.Data) is not CatalogSaved saved) continue;
                snapshot = new(snapshot.Entries.Add(saved.Entry)); pending.Remove(item); progress = true;
            }
            if (!progress) throw new InvalidDataException("Stored calendar catalog contains invalid or dangling records");
        }
        return snapshot;
    }
}
