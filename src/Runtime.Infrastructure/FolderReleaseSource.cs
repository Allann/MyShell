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
