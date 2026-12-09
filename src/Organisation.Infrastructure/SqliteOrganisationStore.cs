using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.OrganisationDomain;

namespace MyShell.OrganisationInfrastructure;

/// <summary>
/// Widget-owned SQLite storage: the structure as one document, and an outbox of published facts.
/// Each change reads, validates and writes inside one immediate transaction, so the structure and
/// its facts are saved together or not at all, and concurrent writers are serialised.
/// </summary>
public sealed class SqliteOrganisationStore(string databasePath, TimeProvider clock) : IOrganisationStore
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS structure (id INTEGER PRIMARY KEY CHECK (id = 1), document TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS outbox (position INTEGER PRIMARY KEY AUTOINCREMENT, type TEXT NOT NULL, effective TEXT NOT NULL, recorded TEXT NOT NULL, data TEXT NOT NULL);
        """;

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
        var before = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var result = change(before);
        if (result is not Result<Structure>.Accepted { Value: var after }) return result;

        await ExecuteAsync(connection, transaction, "INSERT INTO structure(id, document) VALUES (1, $document) ON CONFLICT(id) DO UPDATE SET document = excluded.document",
            cancellationToken, ("$document", JsonSerializer.Serialize(after.ToDocument(), OrganisationJson.Options))).ConfigureAwait(false);
        var recorded = clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture);
        foreach (var fact in after.FactsSince(before))
        {
            await ExecuteAsync(connection, transaction, "INSERT INTO outbox(type, effective, recorded, data) VALUES ($type, $effective, $recorded, $data)", cancellationToken,
                ("$type", fact.Type), ("$effective", fact.Effective.ToString("O", CultureInfo.InvariantCulture)), ("$recorded", recorded),
                ("$data", JsonSerializer.Serialize(fact, fact.GetType(), OrganisationJson.Options))).ConfigureAwait(false);
        }
        cancellationToken.ThrowIfCancellationRequested();
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async Task<IReadOnlyList<PublishedFact>> FactsAfterAsync(long position, int limit, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT position, type, effective, recorded, data FROM outbox WHERE position > $position ORDER BY position LIMIT $limit";
        command.Parameters.AddWithValue("$position", position);
        command.Parameters.AddWithValue("$limit", limit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var facts = new List<PublishedFact>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            facts.Add(new(reader.GetInt64(0), reader.GetString(1), DateOnly.ParseExact(reader.GetString(2), "O", CultureInfo.InvariantCulture),
                DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture), reader.GetString(4)));
        }
        return facts;
    }

    public async Task<OrganisationSnapshot> SnapshotAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        // One transaction, so the structure and the position describe the same moment.
        using var transaction = connection.BeginTransaction(deferred: true);
        var structure = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COALESCE(MAX(position), 0) FROM outbox";
        var position = (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
        return new(structure.ToDocument(), position);
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false, DefaultTimeout = 30 }.ToString());
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, null, Schema, cancellationToken).ConfigureAwait(false);
        return connection;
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
