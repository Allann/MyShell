using Xunit;

namespace Runtime.Tests;

/// <summary>
/// Default scenario AC-3: scripts/Get-BuildId.ps1 identifies a widget build by the content of its image inputs
/// (published folder and Containerfile), so rebuilding unchanged code keeps the widget's approved folder and data.
/// </summary>
public sealed class BuildIdTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "myshell-build-id-" + Guid.NewGuid().ToString("N"));
    private string Published => Path.Combine(_root, "published");
    private string Containerfile => Path.Combine(_root, "Containerfile");

    public BuildIdTests()
    {
        Directory.CreateDirectory(Path.Combine(Published, "wwwroot"));
        File.WriteAllText(Path.Combine(Published, "People.dll"), "assembly");
        File.WriteAllText(Path.Combine(Published, "wwwroot", "index.html"), "<p>people</p>");
        File.WriteAllText(Containerfile, "FROM base");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void TheIdIsAHexDigestThatRepeatsForTheSameInputs()
    {
        var first = BuildId();

        Assert.Matches("^[0-9a-f]{64}$", first);
        Assert.Equal(first, BuildId());
    }

    [Fact]
    public void RewritingIdenticalFilesKeepsTheId()
    {
        var before = BuildId();
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(1));

        Assert.Equal(before, BuildId());
    }

    [Fact]
    public void ChangedContentChangesTheId()
    {
        var before = BuildId();
        File.WriteAllText(Path.Combine(Published, "wwwroot", "index.html"), "<p>people v2</p>");

        Assert.NotEqual(before, BuildId());
    }

    [Fact]
    public void ARenamedOrAddedFileChangesTheId()
    {
        var before = BuildId();
        File.Move(Path.Combine(Published, "wwwroot", "index.html"), Path.Combine(Published, "wwwroot", "home.html"));
        var renamed = BuildId();
        File.WriteAllText(Path.Combine(Published, "extra.json"), "{}");

        Assert.NotEqual(before, renamed);
        Assert.NotEqual(renamed, BuildId());
    }

    [Fact]
    public void AChangedContainerfileChangesTheId()
    {
        var before = BuildId();
        File.WriteAllText(Containerfile, "FROM base\nENV X=1");

        Assert.NotEqual(before, BuildId());
    }

    private string BuildId()
    {
        var result = PowerShellScript.Run("scripts/Get-BuildId.ps1", "-Published", Published, "-Containerfile", Containerfile);
        result.AssertSucceeded();
        return result.Output.Trim();
    }
}
