using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.OrganisationDomain;

namespace MyShell.OrganisationInfrastructure;

/// <summary>
/// Widget-owned SQLite storage: the structure as one document, and its published facts in the shared event outbox.
/// Each change reads, validates and writes inside one immediate transaction, so the structure and its facts are saved
/// together or not at all, and concurrent writers are serialised.
/// </summary>
public sealed class SqliteOrganisationStore(string databasePath, TimeProvider clock) : IOrganisationStore
{
    private const string Schema = "CREATE TABLE IF NOT EXISTS structure (id INTEGER PRIMARY KEY CHECK (id = 1), document TEXT NOT NULL)";

    /// <summary>An unopened connection to the database, for event delivery's outbox relay and consumers.</summary>
    public static SqliteConnection Connect(string databasePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        return new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false, DefaultTimeout = 30 }.ToString());
    }

    public async Task<Structure> ReadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        return await ReadAsync(connection, null, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<Structure>> ChangeAsync(Func<Structure, Result<Structure>> change, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        // BEGIN IMMEDIATE serialises read-validate-write across requests and processes; disposal rolls back on failure.
        using var transaction = connection.BeginTransaction(deferred: false);
        var result = await ChangeWithinAsync(connection, transaction, change, cancellationToken).ConfigureAwait(false);
        if (result is not Result<Structure>.Accepted) return result;
        cancellationToken.ThrowIfCancellationRequested();
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>
    /// Applies a change inside the caller's transaction, such as an event consumer's, which commits or rolls back the
    /// structure and its facts together with its own records.
    /// </summary>
    public async Task<Result<Structure>> ChangeWithinAsync(SqliteConnection connection, SqliteTransaction transaction, Func<Structure, Result<Structure>> change,
        CancellationToken cancellationToken = default)
    {
        await EnsureSchemaAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var before = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var result = change(before);
        if (result is not Result<Structure>.Accepted { Value: var after }) return result;

        await ExecuteAsync(connection, transaction, "INSERT INTO structure(id, document) VALUES (1, $document) ON CONFLICT(id) DO UPDATE SET document = excluded.document",
            cancellationToken, ("$document", JsonSerializer.Serialize(after.ToDocument(), OrganisationJson.Options))).ConfigureAwait(false);
        var recorded = clock.GetUtcNow();
        foreach (var fact in after.FactsSince(before))
            await SqliteOutbox.AppendAsync(connection, transaction, fact.Type, JsonSerializer.Serialize(fact, fact.GetType(), OrganisationJson.Options), recorded, cancellationToken).ConfigureAwait(false);
        return result;
    }

    public Task<Result<Structure>> ChangeWithinAsync(SqliteConnection connection, SqliteTransaction transaction, Func<Structure, Structure> change,
        CancellationToken cancellationToken = default) =>
        ChangeWithinAsync(connection, transaction, s => new Result<Structure>.Accepted(change(s)), cancellationToken);

    public async Task<IReadOnlyList<PublishedFact>> FactsAfterAsync(long position, int limit, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT position, type, time, data FROM event_outbox WHERE position > $position ORDER BY position LIMIT $limit";
        command.Parameters.AddWithValue("$position", position);
        command.Parameters.AddWithValue("$limit", limit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var facts = new List<PublishedFact>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var data = reader.GetString(3);
            facts.Add(new(reader.GetInt64(0), reader.GetString(1), EffectiveOf(data),
                DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind), data));
        }
        return facts;
    }

    /// <summary>Every fact carries its effective date in its data.</summary>
    private static DateOnly EffectiveOf(string data)
    {
        using var document = JsonDocument.Parse(data);
        return DateOnly.ParseExact(document.RootElement.GetProperty("effective").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public async Task<OrganisationSnapshot> SnapshotAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        // One transaction, so the structure and the position describe the same moment.
        using var transaction = connection.BeginTransaction(deferred: true);
        var structure = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var position = await SqliteOutbox.PositionAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var timelines = structure.Timelines();
        // Login links are People's to publish, so Organisation does not pass them on.
        return new(structure.ToDocument() with { Logins = null }, timelines.ReportingLines, timelines.Designations, timelines.WorkCalendars, position);
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = Connect(databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = connection.BeginTransaction(deferred: false);
        await EnsureSchemaAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }

    private static async Task EnsureSchemaAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await ExecuteAsync(connection, transaction, Schema, cancellationToken).ConfigureAwait(false);
        await SqliteOutbox.EnsureAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        await MigrateLegacyOutboxAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Moves facts recorded before event delivery from Organisation's own <c>outbox</c> table into the shared outbox,
    /// keeping their positions, so consumers that followed them by position lose nothing. They are published once delivered.
    /// </summary>
    private static async Task MigrateLegacyOutboxAsync(SqliteConnection connection, SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        await using (var exists = connection.CreateCommand())
        {
            exists.Transaction = transaction;
            exists.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'outbox'";
            if ((long)(await exists.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))! == 0) return;
        }
        var legacy = new List<(long Position, string Type, string Recorded, string Data)>();
        await using (var read = connection.CreateCommand())
        {
            read.Transaction = transaction;
            read.CommandText = "SELECT position, type, recorded, data FROM outbox ORDER BY position";
            await using var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                legacy.Add((reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        }
        foreach (var fact in legacy)
        {
            var recorded = DateTimeOffset.Parse(fact.Recorded, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            await ExecuteAsync(connection, transaction, "INSERT INTO event_outbox(position, id, type, time, data) VALUES ($position, $id, $type, $time, $data)", cancellationToken,
                ("$position", fact.Position), ("$id", Guid.CreateVersion7(recorded).ToString()), ("$type", fact.Type), ("$time", fact.Recorded), ("$data", fact.Data)).ConfigureAwait(false);
        }
        await ExecuteAsync(connection, transaction, "DROP TABLE outbox", cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Structure> ReadAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT document FROM structure WHERE id = 1";
        if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not string json) return Structure.Empty;
        var document = JsonSerializer.Deserialize<StructureDocument>(json, OrganisationJson.Options) ?? throw new InvalidDataException("Stored organisation document is empty.");
        return Structure.FromDocument(document);
    }

    private static async Task ExecuteAsync(SqliteConnection connection, SqliteTransaction? transaction, string sql, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
