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
    public void ScenarioPreparationScriptsDiscoverPodmanBeforeStarting()
    {
        foreach (var script in new[]
        {
            "scripts/Prepare-FirstShellScenario.ps1",
            "scripts/Prepare-CalendarScenario.ps1",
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
