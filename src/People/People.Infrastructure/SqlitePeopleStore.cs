using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.PeopleDomain;

namespace MyShell.PeopleInfrastructure;

/// <summary>
/// Widget-owned SQLite storage: the directory as one document, and its published facts in the shared event outbox.
/// Each change reads, validates and writes inside one immediate transaction, so the directory and its facts are saved
/// together or not at all, and concurrent writers are serialised.
/// </summary>
public sealed class SqlitePeopleStore(string databasePath, TimeProvider clock) : IPeopleStore
{
    private const string Schema = "CREATE TABLE IF NOT EXISTS directory (id INTEGER PRIMARY KEY CHECK (id = 1), document TEXT NOT NULL)";

    /// <summary>An unopened connection to the database, for event delivery's outbox relay and consumers.</summary>
    public static SqliteConnection Connect(string databasePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        return new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false, DefaultTimeout = 30 }.ToString());
    }

    public async Task<PeopleDirectory> ReadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        return await ReadAsync(connection, null, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PeopleDirectory>> ChangeAsync(Func<PeopleDirectory, Result<PeopleDirectory>> change, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        // BEGIN IMMEDIATE serialises read-validate-write across requests and processes; disposal rolls back on failure.
        using var transaction = connection.BeginTransaction(deferred: false);
        var result = await ChangeWithinAsync(connection, transaction, change, cancellationToken).ConfigureAwait(false);
        if (result is not Result<PeopleDirectory>.Accepted) return result;
        cancellationToken.ThrowIfCancellationRequested();
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Applies a change inside the caller's transaction, such as an event consumer's, saving the directory and its facts.</summary>
    public async Task<Result<PeopleDirectory>> ChangeWithinAsync(SqliteConnection connection, SqliteTransaction transaction,
        Func<PeopleDirectory, Result<PeopleDirectory>> change, CancellationToken cancellationToken = default)
    {
        await EnsureSchemaAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var before = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var result = change(before);
        if (result is not Result<PeopleDirectory>.Accepted { Value: var after } || ReferenceEquals(before, after)) return result;

        await ExecuteAsync(connection, transaction, "INSERT INTO directory(id, document) VALUES (1, $document) ON CONFLICT(id) DO UPDATE SET document = excluded.document",
            cancellationToken, ("$document", JsonSerializer.Serialize(after.ToDocument(), PeopleJson.Options))).ConfigureAwait(false);
        var recorded = clock.GetUtcNow();
        foreach (var fact in after.FactsSince(before, Today))
            await SqliteOutbox.AppendAsync(connection, transaction, fact.Type, Payload(fact), recorded, cancellationToken).ConfigureAwait(false);
        foreach (var fact in after.LoginFactsSince(before))
            await SqliteOutbox.AppendAsync(connection, transaction, fact.Type, JsonSerializer.Serialize(new LoginLink(fact.Subject, fact.Person), PeopleJson.Options), recorded, cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>A fact's payload: the published profile, plus the last day worked for <c>person.departed</c>.</summary>
    public static string Payload(PersonFact fact)
    {
        var payload = JsonSerializer.SerializeToNode(fact.Profile, PeopleJson.Options)!.AsObject();
        if (fact.LastDay is { } lastDay) payload["lastDay"] = lastDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return payload.ToJsonString(PeopleJson.Options);
    }

    public async Task<IReadOnlyList<OutboxFact>> FactsAfterAsync(long position, int limit, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT position, type, time, data FROM event_outbox WHERE position > $position ORDER BY position LIMIT $limit";
        command.Parameters.AddWithValue("$position", position);
        command.Parameters.AddWithValue("$limit", limit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var facts = new List<OutboxFact>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            facts.Add(new(reader.GetInt64(0), reader.GetString(1),
                DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind), reader.GetString(3)));
        return facts;
    }

    public async Task<PeopleSnapshot> SnapshotAsync(int page, int size, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        // One transaction, so the profiles and the position describe the same moment.
        using var transaction = connection.BeginTransaction(deferred: true);
        var directory = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var position = await SqliteOutbox.PositionAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var profiles = directory.PublishedProfiles(Today);
        var shown = profiles.Skip((page - 1) * size).Take(size).ToList();
        return new(shown, directory.LoginLinks(shown), position, page, size, profiles.Count);
    }

    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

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
    }

    private static async Task<PeopleDirectory> ReadAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT document FROM directory WHERE id = 1";
        if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not string json) return PeopleDirectory.Empty;
        var document = JsonSerializer.Deserialize<DirectoryDocument>(json, PeopleJson.Options) ?? throw new InvalidDataException("Stored people document is empty.");
        return PeopleDirectory.FromDocument(document);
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
