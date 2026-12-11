using Xunit;

namespace Runtime.Tests;

/// <summary>Default scenario AC-3: scripts/Sync-ApprovedReleases.ps1 approves each prepared release under a folder named by its build id.</summary>
public sealed class ApprovedReleaseSyncTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "myshell-sync-" + Guid.NewGuid().ToString("N"));
    private string Releases => Path.Combine(_root, "releases");
    private string Approved => Path.Combine(_root, "approved");

    public ApprovedReleaseSyncTests() => Directory.CreateDirectory(Approved);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void FirstApprovalCopiesTheReleaseUnderItsBuildId()
    {
        Release("people", "aaaaaaaaaaaabbbbbbbb", "people v1");

        Sync().AssertSucceeded();

        Assert.Equal(["people-aaaaaaaaaaaa"], ApprovedFolders());
        Assert.Equal("people v1", File.ReadAllText(Path.Combine(Approved, "people-aaaaaaaaaaaa", "release.json")));
        Assert.True(File.Exists(Path.Combine(Approved, "people-aaaaaaaaaaaa", "image.tar")));
        Assert.False(File.Exists(Path.Combine(Approved, "people-aaaaaaaaaaaa", "build-id")));
    }

    [Fact]
    public void AnUnchangedReleaseLeavesItsApprovedFolderUntouched()
    {
        Release("people", "aaaaaaaaaaaa", "people v1");
        Sync().AssertSucceeded();
        var marker = Path.Combine(Approved, "people-aaaaaaaaaaaa", "release.json");
        var written = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(marker, written);

        Release("people", "aaaaaaaaaaaa", "people v1 rebuilt");
        Sync().AssertSucceeded();

        Assert.Equal(["people-aaaaaaaaaaaa"], ApprovedFolders());
        Assert.Equal("people v1", File.ReadAllText(marker));
        Assert.Equal(written, File.GetLastWriteTimeUtc(marker));
    }

    [Fact]
    public void AChangedReleaseReplacesItsOldApprovedFolder()
    {
        Release("people", "aaaaaaaaaaaa", "people v1");
        Sync().AssertSucceeded();

        Release("people", "cccccccccccc", "people v2");
        Sync().AssertSucceeded();

        Assert.Equal(["people-cccccccccccc"], ApprovedFolders());
        Assert.Equal("people v2", File.ReadAllText(Path.Combine(Approved, "people-cccccccccccc", "release.json")));
    }

    [Fact]
    public void OtherApprovedFoldersAreLeftAlone()
    {
        Directory.CreateDirectory(Path.Combine(Approved, "notes"));
        Directory.CreateDirectory(Path.Combine(Approved, "people-preview"));
        Directory.CreateDirectory(Path.Combine(Approved, "organisation-aaaaaaaaaaaa"));
        Release("people", "aaaaaaaaaaaa", "people v1");
        Release("organisation", "aaaaaaaaaaaa", "organisation v1");

        Sync().AssertSucceeded();

        Assert.Equal(["notes", "organisation-aaaaaaaaaaaa", "people-aaaaaaaaaaaa", "people-preview"], ApprovedFolders());
    }

    [Fact]
    public void AnIncompleteReleaseIsNeverApproved()
    {
        Release("people", "aaaaaaaaaaaa", "people v1");
        Sync().AssertSucceeded();
        Release("people", "cccccccccccc", "people v2");
        File.Delete(Path.Combine(Releases, "people", "image.tar"));

        var result = Sync();

        Assert.NotEqual(0, result.Code);
        Assert.False(File.Exists(Path.Combine(Approved, "people-cccccccccccc", "release.json")));
        Assert.Contains("people-aaaaaaaaaaaa", ApprovedFolders());
    }

    private void Release(string name, string buildId, string declaration)
    {
        var folder = Path.Combine(Releases, name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "release.json"), declaration);
        File.WriteAllText(Path.Combine(folder, "image.tar"), "image of " + declaration);
        File.WriteAllText(Path.Combine(folder, "build-id"), buildId + Environment.NewLine);
    }

    private string[] ApprovedFolders() =>
        [.. Directory.EnumerateDirectories(Approved).Select(Path.GetFileName).Order(StringComparer.Ordinal).Cast<string>()];

    private ScriptResult Sync() =>
        PowerShellScript.Run("scripts/Sync-ApprovedReleases.ps1", "-Releases", Releases, "-Approved", Approved);
}
