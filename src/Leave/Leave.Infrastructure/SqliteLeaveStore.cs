using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.LeaveDomain;

namespace MyShell.LeaveInfrastructure;

/// <summary>
/// Widget-owned SQLite storage: the book as one document, and its published facts in the shared event outbox.
/// Each change reads, validates and writes inside one immediate transaction, so the book and its facts are saved
/// together or not at all, and concurrent writers are serialised.
/// </summary>
public sealed class SqliteLeaveStore(string databasePath, TimeProvider clock)
{
    private const string Schema = "CREATE TABLE IF NOT EXISTS book (id INTEGER PRIMARY KEY CHECK (id = 1), document TEXT NOT NULL)";

    /// <summary>An unopened connection to the database, for event delivery's outbox relay and consumer.</summary>
    public static SqliteConnection Connect(string databasePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        return new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false, DefaultTimeout = 30 }.ToString());
    }

    public async Task<LeaveBook> ReadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        return await ReadAsync(connection, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads, applies <paramref name="change"/> and, when accepted, saves the result and its facts in one transaction.</summary>
    public async Task<Result<LeaveBook>> ChangeAsync(Func<LeaveBook, Result<LeaveBook>> change, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        // BEGIN IMMEDIATE serialises read-validate-write across requests and processes; disposal rolls back on failure.
        using var transaction = connection.BeginTransaction(deferred: false);
        var result = await ChangeWithinAsync(connection, transaction, change, cancellationToken).ConfigureAwait(false);
        if (result is not Result<LeaveBook>.Accepted) return result;
        cancellationToken.ThrowIfCancellationRequested();
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Applies a change inside the caller's transaction, such as an event consumer's, saving the book and its facts.</summary>
    public async Task<Result<LeaveBook>> ChangeWithinAsync(SqliteConnection connection, SqliteTransaction transaction,
        Func<LeaveBook, Result<LeaveBook>> change, CancellationToken cancellationToken = default)
    {
        await EnsureSchemaAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var before = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var result = change(before);
        if (result is not Result<LeaveBook>.Accepted { Value: var after }) return result;

        await ExecuteAsync(connection, transaction, "INSERT INTO book(id, document) VALUES (1, $document) ON CONFLICT(id) DO UPDATE SET document = excluded.document",
            cancellationToken, ("$document", JsonSerializer.Serialize(after.ToDocument(), LeaveJson.Options))).ConfigureAwait(false);
        var recorded = clock.GetUtcNow();
        foreach (var fact in after.FactsSince(before))
            await SqliteOutbox.AppendAsync(connection, transaction, fact.Type, Payload(fact), recorded, cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>
    /// Before slice 2a, Leave applied People's snapshot but kept only its login links. Such an installation forgets having
    /// applied it, so event delivery asks for it once more and Leave gets the people too (S2-9).
    /// </summary>
    public async Task AskAgainForPeopleAsync(string peopleSource, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction(deferred: false);
        if ((await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false)).FedByPeople) return;
        await SqliteInbox.EnsureAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, "DELETE FROM event_sources WHERE source = $source", cancellationToken, ("$source", peopleSource)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A fact's payload: the published request, or the published balance.</summary>
    public static string Payload(LeaveFact fact) =>
        fact.Request is { } request ? JsonSerializer.Serialize(request, LeaveJson.Options) : JsonSerializer.Serialize(fact.Balance, LeaveJson.Options);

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

    /// <summary>Every request and balance, with the outbox position they describe, read in one transaction.</summary>
    public async Task<LeaveSnapshot> SnapshotAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = connection.BeginTransaction(deferred: true);
        var book = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var position = await SqliteOutbox.PositionAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var (requests, balances) = book.Published();
        return new(requests, balances, position);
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
    }

    private static async Task<LeaveBook> ReadAsync(SqliteConnection connection, SqliteTransaction? transaction, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT document FROM book WHERE id = 1";
        if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not string json) return LeaveBook.Empty;
        var document = JsonSerializer.Deserialize<LeaveDocument>(json, LeaveJson.Options) ?? throw new InvalidDataException("Stored leave document is empty.");
        return LeaveBook.FromDocument(document);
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
