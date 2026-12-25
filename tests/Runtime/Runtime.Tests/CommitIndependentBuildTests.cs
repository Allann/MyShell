using System.Diagnostics;
using Xunit;

namespace Runtime.Tests;

/// <summary>
/// Default scenario AC-5: committing doesn't change a widget's build id, so the next F5 keeps its installation and data.
/// Publishes a small project at two commits, under this repository's own build settings.
/// </summary>
public sealed class CommitIndependentBuildTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "myshell-commit-build-" + Guid.NewGuid().ToString("N"));
    private string Project => Path.Combine(_root, "Widget.csproj");
    private string Published => Path.Combine(_root, "artifacts");

    public CommitIndependentBuildTests()
    {
        Directory.CreateDirectory(_root);
        var settings = Path.Combine(Path.GetDirectoryName(Workspace.File("MyShell.slnx"))!, "Directory.Build.props");
        if (File.Exists(settings)) File.Copy(settings, Path.Combine(_root, "Directory.Build.props"));
        File.WriteAllText(Project, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(_root, "Widget.cs"), "public static class Widget { public static int One() => 1; }");
        File.WriteAllText(Path.Combine(_root, ".gitignore"), "bin/\nobj/\nartifacts/\n");
        Run("git", "init", "--quiet");
        // Source links are only written for a known host, as this repository's remote is.
        Run("git", "remote", "add", "origin", "https://github.com/example/widget.git");
        Run("git", "add", ".");
    }

    public void Dispose()
    {
        if (!Directory.Exists(_root)) return;
        // Git marks its object files read-only, which stops Windows deleting them.
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void ANewCommitKeepsTheBuildIdOfUnchangedCode()
    {
        Commit("first");
        var before = PublishedBuildId();
        Commit("second");

        var after = PublishedBuildId();

        Assert.Equal(before, after);
    }

    private void Commit(string message) =>
        Run("git", "-c", "user.name=Test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "--allow-empty", "-m", message);

    private string PublishedBuildId()
    {
        Run("dotnet", "publish", Project, "-c", "Release", "-o", Published, "--nologo", "-nodeReuse:false");
        var result = PowerShellScript.Run("scripts/Get-BuildId.ps1", "-Published", Published, "-Containerfile", Project);
        result.AssertSucceeded();
        return result.Output.Trim();
    }

    private void Run(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program) { WorkingDirectory = _root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"{program} {string.Join(' ', arguments)} failed: {output}{error.Result}");
    }
}
