using System.Text.Json;
using Xunit;

namespace Runtime.Tests;

public class StartupConfigurationTests
{
    [Fact]
    public void VsCodePreparationTasksUseAvailableWindowsPowerShell()
    {
        var tasks = LoadJson(" .vscode/tasks.json".TrimStart());
        var taskArray = tasks.RootElement.GetProperty("tasks").EnumerateArray();

        foreach (var task in taskArray)
        {
            Assert.Equal("powershell.exe", task.GetProperty("command").GetString());
            Assert.Contains("-NoProfile", task.GetProperty("args").EnumerateArray().Select(argument => argument.GetString()));
        }
    }

    [Fact]
    public void VsCodeOffersTheDefaultAndEventsScenariosOnly()
    {
        var launch = LoadJson(".vscode/launch.json");
        var configurations = launch.RootElement.GetProperty("configurations").EnumerateArray().ToArray();

        Assert.Equal(["Default scenario", "Events scenario (Calendar and Organisation)"],
            configurations.Select(configuration => configuration.GetProperty("name").GetString()));
        var scenario = configurations[0];
        Assert.Equal("prepare-default-scenario", scenario.GetProperty("preLaunchTask").GetString());
        Assert.Equal("${workspaceFolder}/artifacts/default-scenario/debug.env", scenario.GetProperty("envFile").GetString());
        Assert.Equal("${workspaceFolder}/src/Runtime/Runtime/bin/Debug/net10.0/Runtime.dll", scenario.GetProperty("program").GetString());
    }

    [Fact]
    public void TheDefaultScenarioTaskRunsItsPreparationScript()
    {
        var tasks = LoadJson(".vscode/tasks.json");
        var task = tasks.RootElement.GetProperty("tasks").EnumerateArray()
            .Single(candidate => candidate.GetProperty("label").GetString() == "prepare-default-scenario");

        Assert.Contains("${workspaceFolder}/scripts/Prepare-DefaultScenario.ps1",
            task.GetProperty("args").EnumerateArray().Select(argument => argument.GetString()));
    }

    [Fact]
    public void TheDefaultScenarioPreparesEveryProductWidgetOnOneShell()
    {
        var source = File.ReadAllText(FindWorkspaceFile("scripts/Prepare-DefaultScenario.ps1"));

        Assert.Contains("Prepare-FirstShellScenario.ps1", source);
        foreach (var widget in new[] { "Calendar", "Organisation", "People" })
            Assert.Matches($@"Prepare-{widget}Scenario\.ps1'\)[^\r\n]*-SkipShell", source);
        Assert.Contains("Sync-ApprovedReleases.ps1", source);
        Assert.Contains("'myshell-default'", source);
        Assert.Contains("artifacts/default-scenario", source);
    }

    [Fact]
    public void TheDefaultScenarioStartsItsStoppedWidgetContainersOnceReleasesAreApproved()
    {
        var source = File.ReadAllText(FindWorkspaceFile("scripts/Prepare-DefaultScenario.ps1"));

        Assert.Matches(@"(?s)& \(Join-Path \$PSScriptRoot 'Sync-ApprovedReleases\.ps1'\).*& \(Join-Path \$PSScriptRoot 'Start-ScenarioContainers\.ps1'\)[^\r\n]*-ResourcePrefix \$ResourcePrefix", source);
    }

    [Fact]
    public void CalendarPreparationCanJoinAPreparedShell()
    {
        var source = File.ReadAllText(FindWorkspaceFile("scripts/Prepare-CalendarScenario.ps1"));

        Assert.Contains("[switch]$SkipShell", source);
        Assert.Matches(@"if \(!\$SkipShell\)\s*\{\s*& \(Join-Path \$PSScriptRoot 'Prepare-FirstShellScenario\.ps1'\)", source);
    }

    [Fact]
    public void EveryContainerfileCanCopyItsPublishedArtifacts()
    {
        var ignore = File.ReadAllLines(FindWorkspaceFile(".containerignore")).Select(line => line.Trim()).ToHashSet();
        var sources = Path.Combine(Path.GetDirectoryName(FindWorkspaceFile(".containerignore"))!, "src");
        var copied = Directory.EnumerateFiles(sources, "Containerfile", SearchOption.AllDirectories)
            .SelectMany(file => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), @"COPY artifacts/([\w-]+)/")
                .Select(match => (Containerfile: file, Folder: match.Groups[1].Value)))
            .ToArray();

        Assert.NotEmpty(copied);
        foreach (var (containerfile, folder) in copied)
            Assert.True(ignore.Contains($"!artifacts/{folder}/") && ignore.Contains($"!artifacts/{folder}/**"),
                $"{containerfile} copies artifacts/{folder}/, which .containerignore leaves out of the build context.");
    }

    [Fact]
    public void ScenarioPreparationScriptsDiscoverPodmanBeforeStarting()
    {
        foreach (var script in new[]
        {
            "scripts/Prepare-FirstShellScenario.ps1",
            "scripts/Prepare-CalendarScenario.ps1",
            "scripts/Prepare-DefaultScenario.ps1",
            "scripts/Test-CalendarQa.ps1"
        })
        {
            var source = File.ReadAllText(FindWorkspaceFile(script));
            Assert.Contains("Get-Command", source);
        }
    }

    private static JsonDocument LoadJson(string relativePath) =>
        JsonDocument.Parse(File.ReadAllText(FindWorkspaceFile(relativePath)));

    private static string FindWorkspaceFile(string relativePath)
    {
        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, relativePath.Replace('/', '\\'));
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new FileNotFoundException("Could not find workspace file.", relativePath);
    }
}
