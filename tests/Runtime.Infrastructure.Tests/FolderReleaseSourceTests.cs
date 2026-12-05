using MyShell.Runtime.Infrastructure;
using Xunit;

namespace Runtime.Infrastructure.Tests;

public sealed class FolderReleaseSourceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("myshell-source-").FullName;

    [Fact]
    public async Task WatchingReportsReleaseFilesPublishedAndRemovedInsideReleaseFolders()
    {
        var source = new FolderReleaseSource(_root);
        var changes = 0;
        using (source.Watch(() => Interlocked.Increment(ref changes)))
        {
            var folder = Path.Combine(_root, "calc");
            Directory.CreateDirectory(folder);
            await Until(() => Volatile.Read(ref changes) > 0);
            var seen = Volatile.Read(ref changes);
            await File.WriteAllTextAsync(Path.Combine(folder, FolderReleaseSource.Declaration), "{}");
            await Until(() => Volatile.Read(ref changes) > seen);
            seen = Volatile.Read(ref changes);
            Directory.Delete(folder, true);
            await Until(() => Volatile.Read(ref changes) > seen);
        }
        var afterDispose = Volatile.Read(ref changes);
        Directory.CreateDirectory(Path.Combine(_root, "later"));
        await Task.Delay(300);
        Assert.Equal(afterDispose, Volatile.Read(ref changes));
    }

    [Fact]
    public void WatchingCreatesAMissingApprovedFolder()
    {
        var root = Path.Combine(_root, "not-yet");
        using (new FolderReleaseSource(root).Watch(() => { })) Assert.True(Directory.Exists(root));
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition(), "No change notification arrived.");
    }

    public void Dispose() => Directory.Delete(_root, true);
}
