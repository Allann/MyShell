using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace MyShell.Runtime.Infrastructure;

/// <summary>
/// Installation catalog in a runtime-owned SQLite file: operational metadata only (runtime identity,
/// installation identity, approved release, cache location, allocation, owned resource names, phase, and rejected
/// release folders with their diagnosis).
/// Never widget or user data. Each call opens its own connection, so a restarted runtime simply reopens the file.
/// </summary>
public sealed class SqliteInstallationCatalog(string path) : IInstallationCatalog
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS runtime (singleton INTEGER PRIMARY KEY CHECK (singleton = 1), identity TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS installations (
            id TEXT PRIMARY KEY, release_folder TEXT NOT NULL, release TEXT NOT NULL, cached_archive TEXT NOT NULL,
            origin TEXT NOT NULL UNIQUE, container TEXT NOT NULL UNIQUE, owned_image TEXT NOT NULL UNIQUE, phase TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS rejections (
            release_folder TEXT PRIMARY KEY, widget_id TEXT NOT NULL, title TEXT NOT NULL, version TEXT NOT NULL, image TEXT, error TEXT NOT NULL);
        """;

    public string Path { get; } = System.IO.Path.GetFullPath(path);

    public async Task<RuntimeIdentity> RuntimeIdentity(CancellationToken token)
    {
        await using var connection = await Open(token);
        var command = connection.CreateCommand();
        command.CommandText = "INSERT OR IGNORE INTO runtime (singleton, identity) VALUES (1, $identity); SELECT identity FROM runtime;";
        command.Parameters.AddWithValue("$identity", "r" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)));
        return new((string)(await command.ExecuteScalarAsync(token))!);
    }

    public async Task<IReadOnlyList<InstallationRecord>> Installations(CancellationToken token)
    {
        await using var connection = await Open(token);
        var command = connection.CreateCommand();
        command.CommandText = "SELECT id, release_folder, release, cached_archive, origin, container, owned_image, phase FROM installations ORDER BY id;";
        await using var reader = await command.ExecuteReaderAsync(token);
        var installations = new List<InstallationRecord>();
        while (await reader.ReadAsync(token))
            installations.Add(new(new InstallationId(reader.GetString(0)), reader.GetString(1),
                JsonSerializer.Deserialize<WidgetRelease>(reader.GetString(2), WidgetContractJson.Options)!,
                reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetString(6), Enum.Parse<InstallationPhase>(reader.GetString(7))));
        return installations;
    }

    public async Task Save(InstallationRecord installation, CancellationToken token)
    {
        const string sql = """
            INSERT INTO installations (id, release_folder, release, cached_archive, origin, container, owned_image, phase)
            VALUES ($id, $folder, $release, $cache, $origin, $container, $image, $phase)
            ON CONFLICT (id) DO UPDATE SET release_folder = $folder, release = $release, cached_archive = $cache,
                origin = $origin, container = $container, owned_image = $image, phase = $phase;
            """;
        try
        {
            await Execute(sql, token, ("$id", installation.Id.Value), ("$folder", installation.ReleaseFolder),
                ("$release", JsonSerializer.Serialize(installation.Release, WidgetContractJson.Options)), ("$cache", installation.CachedArchive),
                ("$origin", installation.Origin), ("$container", installation.Container), ("$image", installation.OwnedImage),
                ("$phase", installation.Phase.ToString()));
        }
        catch (SqliteException error) when (error.SqliteErrorCode == 19)
        {
            throw new InvalidOperationException("Installation allocation conflicts with another installation: " + error.Message, error);
        }
    }

    public Task Delete(InstallationId id, CancellationToken token) =>
        Execute("DELETE FROM installations WHERE id = $id;", token, ("$id", id.Value));

    public async Task<IReadOnlyList<RejectedRelease>> Rejections(CancellationToken token)
    {
        await using var connection = await Open(token);
        var command = connection.CreateCommand();
        command.CommandText = "SELECT release_folder, widget_id, title, version, image, error FROM rejections ORDER BY release_folder;";
        await using var reader = await command.ExecuteReaderAsync(token);
        var rejections = new List<RejectedRelease>();
        while (await reader.ReadAsync(token))
            rejections.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetString(5)));
        return rejections;
    }

    public Task Reject(RejectedRelease rejection, CancellationToken token) => Execute("""
        INSERT INTO rejections (release_folder, widget_id, title, version, image, error) VALUES ($folder, $id, $title, $version, $image, $error)
        ON CONFLICT (release_folder) DO UPDATE SET widget_id = $id, title = $title, version = $version, image = $image, error = $error;
        """, token, ("$folder", rejection.ReleaseFolder), ("$id", rejection.WidgetId), ("$title", rejection.Title),
        ("$version", rejection.Version), ("$image", rejection.Image), ("$error", rejection.Error));

    public Task ForgetRejection(string releaseFolder, CancellationToken token) =>
        Execute("DELETE FROM rejections WHERE release_folder = $folder;", token, ("$folder", releaseFolder));

    /// <summary>Runs one statement on its own connection; a null value is stored as NULL.</summary>
    private async Task Execute(string sql, CancellationToken token, params (string Name, object? Value)[] parameters)
    {
        await using var connection = await Open(token);
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(token);
    }

    private async Task<SqliteConnection> Open(CancellationToken token)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        // No pooling: the file is released when the runtime stops, so restarts and test cleanup see a closed file.
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path, Pooling = false }.ToString());
        await connection.OpenAsync(token);
        var schema = connection.CreateCommand();
        schema.CommandText = Schema;
        await schema.ExecuteNonQueryAsync(token);
        return connection;
    }
}
