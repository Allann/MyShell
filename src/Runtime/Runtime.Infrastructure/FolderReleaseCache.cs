using System.Text.Json;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace MyShell.Runtime.Infrastructure;

/// <summary>Caches each installation's release as {root}/{installation}/image.tar and release.json.</summary>
public sealed class FolderReleaseCache(string root) : IReleaseCache
{
    private string Folder(InstallationId installation) => Path.Combine(root, installation.Value);

    public async Task<string> Store(InstallationId installation, string archive, WidgetRelease release, CancellationToken token)
    {
        var folder = Folder(installation);
        Directory.CreateDirectory(folder);
        var cached = Path.Combine(folder, FolderReleaseSource.ArchiveName);
        await using (var source = File.OpenRead(archive))
        await using (var target = File.Create(cached))
            await source.CopyToAsync(target, token);
        await File.WriteAllTextAsync(Path.Combine(folder, FolderReleaseSource.Declaration), JsonSerializer.Serialize(release, WidgetContractJson.Options), token);
        return cached;
    }

    public CachedRelease? Find(InstallationId installation)
    {
        var archive = Path.Combine(Folder(installation), FolderReleaseSource.ArchiveName);
        if (!File.Exists(archive)) return null;
        return new(archive, ReadDeclaration(Path.Combine(Folder(installation), FolderReleaseSource.Declaration)));
    }

    public void Delete(InstallationId installation)
    {
        if (Directory.Exists(Folder(installation))) Directory.Delete(Folder(installation), true);
    }

    private static WidgetRelease? ReadDeclaration(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<WidgetRelease>(File.ReadAllText(path), WidgetContractJson.Options) : null; }
        catch (JsonException) { return null; }
    }
}
