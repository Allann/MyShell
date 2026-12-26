using Microsoft.Data.Sqlite;

namespace MyShell.EventDelivery;

/// <summary>
/// The consuming side's record of what it has applied: the id of every applied event, and per source the position its
/// snapshot was taken at. Both are written in the same transaction as the change the event causes.
/// </summary>
public static class SqliteInbox
{
    public static async Task EnsureAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS event_inbox (id TEXT PRIMARY KEY, source TEXT NOT NULL, sequence INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS event_sources (source TEXT PRIMARY KEY, position INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS event_source_origins (source TEXT PRIMARY KEY, origin TEXT NOT NULL);
            """;
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Records the event as applied; false when it was applied before or its source's snapshot already covers it.</summary>
    public static async Task<bool> TryRecordAsync(SqliteConnection connection, SqliteTransaction transaction, CloudEvent received, CancellationToken ct = default)
    {
        if (received.Sequence <= await PositionAsync(connection, transaction, received.Source, ct).ConfigureAwait(false)) return false;
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO event_inbox(id, source, sequence) VALUES ($id, $source, $sequence) ON CONFLICT(id) DO NOTHING";
        command.Parameters.AddWithValue("$id", received.Id.ToString());
        command.Parameters.AddWithValue("$source", received.Source);
        command.Parameters.AddWithValue("$sequence", received.Sequence);
        return await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 1;
    }

    public static async Task<long> PositionAsync(SqliteConnection connection, SqliteTransaction? transaction, string source, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COALESCE((SELECT position FROM event_sources WHERE source = $source), 0)";
        command.Parameters.AddWithValue("$source", source);
        return (long)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }

    /// <summary>Whether a snapshot of the source has been applied, at any position.</summary>
    public static async Task<bool> IsBootstrappedAsync(SqliteConnection connection, SqliteTransaction? transaction, string source, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT EXISTS (SELECT 1 FROM event_sources WHERE source = $source)";
        command.Parameters.AddWithValue("$source", source);
        return (long)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false))! == 1;
    }

    /// <summary>The publisher database the source's copy was taken from; null when its snapshot named none.</summary>
    public static async Task<Guid?> OriginAsync(SqliteConnection connection, SqliteTransaction? transaction, string source, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT origin FROM event_source_origins WHERE source = $source";
        command.Parameters.AddWithValue("$source", source);
        return await command.ExecuteScalarAsync(ct).ConfigureAwait(false) is string origin ? Guid.Parse(origin) : null;
    }

    public static async Task SetOriginAsync(SqliteConnection connection, SqliteTransaction transaction, string source, Guid origin, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO event_source_origins(source, origin) VALUES ($source, $origin) ON CONFLICT(source) DO UPDATE SET origin = excluded.origin";
        command.Parameters.AddWithValue("$source", source);
        command.Parameters.AddWithValue("$origin", origin.ToString());
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public static async Task SetPositionAsync(SqliteConnection connection, SqliteTransaction transaction, string source, long position, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO event_sources(source, position) VALUES ($source, $position) ON CONFLICT(source) DO UPDATE SET position = excluded.position";
        command.Parameters.AddWithValue("$source", source);
        command.Parameters.AddWithValue("$position", position);
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
