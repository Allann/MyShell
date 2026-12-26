using System.Globalization;
using Microsoft.Data.Sqlite;

namespace MyShell.EventDelivery;

/// <summary>An event waiting in, or sent from, a widget's outbox. Position orders a publisher's events and is never reused.</summary>
public sealed record OutboxEvent(long Position, Guid Id, string Type, DateTimeOffset Time, string Data);

/// <summary>
/// The transactional outbox every publishing widget shares. A widget appends events in the same SQLite transaction as the
/// change they record; the relay later sends pending rows in position order and marks each sent once the broker has it.
/// </summary>
public static class SqliteOutbox
{
    public static async Task EnsureAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // AUTOINCREMENT: positions are never reused, even after rows are removed, so a consumer's snapshot position stays meaningful.
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS event_outbox (
                position INTEGER PRIMARY KEY AUTOINCREMENT,
                id TEXT NOT NULL UNIQUE,
                type TEXT NOT NULL,
                time TEXT NOT NULL,
                data TEXT NOT NULL,
                sent INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE IF NOT EXISTS event_origin (only INTEGER PRIMARY KEY CHECK (only = 1), id TEXT NOT NULL);
            SELECT EXISTS (SELECT 1 FROM event_origin)
            """;
        // Looked up first: an insert takes the write lock even when it changes nothing, and the relay comes here often.
        if ((long)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false))! == 1) return;
        command.CommandText = "INSERT INTO event_origin(only, id) VALUES (1, $id) ON CONFLICT DO NOTHING";
        command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>The permanent id of this database: positions are comparable only between events of one origin.</summary>
    public static async Task<Guid> OriginAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT id FROM event_origin";
        return Guid.Parse((string)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false))!);
    }

    /// <summary>Appends an event inside the caller's transaction and returns its position.</summary>
    public static async Task<long> AppendAsync(SqliteConnection connection, SqliteTransaction transaction, string type, string data, DateTimeOffset time, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO event_outbox(id, type, time, data) VALUES($id, $type, $time, $data) RETURNING position";
        command.Parameters.AddWithValue("$id", Guid.CreateVersion7(time).ToString());
        command.Parameters.AddWithValue("$type", type);
        command.Parameters.AddWithValue("$time", time.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$data", data);
        return (long)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }

    /// <summary>The position of the latest appended event, sent or not; 0 when none has been appended.</summary>
    public static async Task<long> PositionAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COALESCE((SELECT seq FROM sqlite_sequence WHERE name = 'event_outbox'), 0)";
        return (long)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }

    public static async Task<IReadOnlyList<OutboxEvent>> PendingAsync(SqliteConnection connection, int limit, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT position, id, type, time, data FROM event_outbox WHERE sent = 0 ORDER BY position LIMIT $limit";
        command.Parameters.AddWithValue("$limit", limit);
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var events = new List<OutboxEvent>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
            events.Add(new(reader.GetInt64(0), Guid.Parse(reader.GetString(1)), reader.GetString(2),
                DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind), reader.GetString(4)));
        return events;
    }

    public static async Task MarkSentAsync(SqliteConnection connection, long position, CancellationToken ct = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE event_outbox SET sent = 1 WHERE position = $position";
        command.Parameters.AddWithValue("$position", position);
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
