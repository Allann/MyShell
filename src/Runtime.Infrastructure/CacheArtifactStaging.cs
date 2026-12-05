using MyShell.Runtime.Domain;

namespace MyShell.Runtime.Infrastructure;

/// <summary>Stages each archive in its own folder under the runtime cache; disposing deletes it.</summary>
public sealed class CacheArtifactStaging(string cacheRoot) : IArtifactStaging
{
    public async Task<IStagedArchive> Stage(string archive, CancellationToken token)
    {
        var folder = Path.Combine(cacheRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var staged = new StagedArchive(folder, Path.Combine(folder, "image.tar"));
        try
        {
            await using var source = File.OpenRead(archive);
            await using var target = File.Create(staged.Path);
            await source.CopyToAsync(target, token);
            return staged;
        }
        catch
        {
            staged.Dispose();
            throw;
        }
    }

    private sealed record StagedArchive(string Folder, string Path) : IStagedArchive
    {
        public void Dispose()
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }
    }
}
