using MyShell.Runtime.Domain;

namespace MyShell.Runtime.Infrastructure;

/// <summary>Approved releases are folders holding release.json and image.tar. Linked folders and files are refused.</summary>
public sealed class FolderReleaseSource(string root) : IReleaseSource
{
    public const string Declaration = "release.json";
    public const string ArchiveName = "image.tar";
    private readonly string _root = Path.GetFullPath(root);

    public IReadOnlyList<FolderScan> Scan()
    {
        Directory.CreateDirectory(_root);
        return [.. Directory.EnumerateDirectories(_root).Select(folder =>
            new FolderScan(folder, File.Exists(Path.Combine(folder, Declaration)), File.Exists(Path.Combine(folder, ArchiveName))))];
    }

    public bool Exists(string folder) => Directory.Exists(folder);

    /// <summary>Watches the approved folder and every release folder in it. A watcher error is also reported as a change.</summary>
    public IDisposable Watch(Action changed)
    {
        Directory.CreateDirectory(_root);
        var watcher = new FileSystemWatcher(_root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        watcher.Created += (_, _) => changed();
        watcher.Changed += (_, _) => changed();
        watcher.Deleted += (_, _) => changed();
        watcher.Renamed += (_, _) => changed();
        watcher.Error += (_, _) => changed();
        watcher.EnableRaisingEvents = true;
        return watcher;
    }

    public Task<string> ReadDeclaration(string folder, CancellationToken token)
    {
        RequireRegular(folder);
        var declaration = Path.Combine(folder, Declaration);
        RequireRegular(declaration);
        return File.ReadAllTextAsync(declaration, token);
    }

    public string Archive(string folder)
    {
        var archive = Path.Combine(folder, ArchiveName);
        RequireRegular(archive);
        return archive;
    }

    private static void RequireRegular(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Release links are not accepted.");
    }
}
