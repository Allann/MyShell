using MyShell.Runtime.Domain;

namespace Runtime.Acceptance.Support;

/// <summary>The real approved-folder source, with its change notifications passed on only while <see cref="Deliver"/> is set.</summary>
public sealed class GatedReleaseSource(IReleaseSource inner) : IReleaseSource
{
    private int _dropped;
    public bool Deliver { get; set; } = true;
    /// <summary>Notifications the real watcher raised but the gate withheld.</summary>
    public int Dropped => Volatile.Read(ref _dropped);

    public IReadOnlyList<FolderScan> Scan() => inner.Scan();
    public bool Exists(string folder) => inner.Exists(folder);
    public Task<string> ReadDeclaration(string folder, CancellationToken token) => inner.ReadDeclaration(folder, token);
    public string Archive(string folder) => inner.Archive(folder);

    public IDisposable Watch(Action changed) => inner.Watch(() =>
    {
        if (Deliver) changed();
        else Interlocked.Increment(ref _dropped);
    });
}
