using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace MyShell.Runtime.Infrastructure;

/// <summary>
/// Installation catalog in a runtime-owned SQLite file: operational metadata only (runtime identity,
/// installation identity, approved release, cache location, allocation, owned resource names, phase).
/// Never widget or user data. Each call opens its own connection, so a restarted runtime simply reopens the file.
/// </summary>
public sealed class SqliteInstallationCatalog(string path) : IInstallationCatalog
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS runtime (singleton INTEGER PRIMARY KEY CHECK (singleton = 1), identity TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS installations (
            id TEXT PRIMARY KEY, release_folder TEXT NOT NULL, release TEXT NOT NULL, cached_archive TEXT NOT NULL,
            origin TEXT NOT NULL UNIQUE, container TEXT NOT NULL UNIQUE, owned_image TEXT NOT NULL UNIQUE, phase TEXT NOT NULL);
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
        await using var connection = await Open(token);
        var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO installations (id, release_folder, release, cached_archive, origin, container, owned_image, phase)
            VALUES ($id, $folder, $release, $cache, $origin, $container, $image, $phase)
            ON CONFLICT (id) DO UPDATE SET release_folder = $folder, release = $release, cached_archive = $cache,
                origin = $origin, container = $container, owned_image = $image, phase = $phase;
            """;
        command.Parameters.AddWithValue("$id", installation.Id.Value);
        command.Parameters.AddWithValue("$folder", installation.ReleaseFolder);
        command.Parameters.AddWithValue("$release", JsonSerializer.Serialize(installation.Release, WidgetContractJson.Options));
        command.Parameters.AddWithValue("$cache", installation.CachedArchive);
        command.Parameters.AddWithValue("$origin", installation.Origin);
        command.Parameters.AddWithValue("$container", installation.Container);
        command.Parameters.AddWithValue("$image", installation.OwnedImage);
        command.Parameters.AddWithValue("$phase", installation.Phase.ToString());
        try { await command.ExecuteNonQueryAsync(token); }
        catch (SqliteException error) when (error.SqliteErrorCode == 19)
        {
            throw new InvalidOperationException("Installation allocation conflicts with another installation: " + error.Message, error);
        }
    }

    public async Task Delete(InstallationId id, CancellationToken token)
    {
        await using var connection = await Open(token);
        var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM installations WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.Value);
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
