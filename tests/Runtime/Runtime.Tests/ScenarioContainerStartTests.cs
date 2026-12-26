using MyShell.Runtime.Domain;
using Xunit;

namespace Runtime.Tests;

/// <summary>Default scenario AC-7: scripts/Start-ScenarioContainers.ps1 starts the widget containers a reboot stopped.</summary>
public sealed class ScenarioContainerStartTests : IAsyncLifetime
{
    private const string Image = "localhost/myshell-container-start-test:1";
    private readonly string _prefix = "myshell-start-" + Guid.NewGuid().ToString("N")[..12];
    private readonly List<string> _created = [];

    public Task InitializeAsync() => PodmanFixture.BuildCalculator(Image);

    public async Task DisposeAsync()
    {
        foreach (var container in _created) await PodmanFixture.Run("rm", "--force", "--ignore", "--volumes", container);
    }

    [Fact]
    public async Task AStoppedWidgetContainerIsStartedAgainWithoutBeingReplaced()
    {
        var widget = await StoppedWidget("i0000000000000001");
        var before = await Inspect(widget, "{{.Id}}");

        var result = StartContainers();

        result.AssertSucceeded();
        Assert.Equal("true", await Inspect(widget, "{{.State.Running}}"));
        Assert.Equal(before, await Inspect(widget, "{{.Id}}"));
    }

    [Fact]
    public async Task ARunningWidgetContainerIsNotRestarted()
    {
        var widget = await StoppedWidget("i0000000000000001");
        await PodmanFixture.Require("start", widget);
        var before = await Inspect(widget, "{{.State.StartedAt}}");

        var result = StartContainers();

        result.AssertSucceeded();
        Assert.Equal(before, await Inspect(widget, "{{.State.StartedAt}}"));
    }

    [Fact]
    public async Task ContainersThatAreNotThisScenariosWidgetsStayStopped()
    {
        var unlabelled = await Create(_prefix + "-i0000000000000001");
        var mismatched = await Create(_prefix + "-copy", Label("i0000000000000002"));
        var otherScenario = await Create(_prefix + "-other-i0000000000000003", Label("i0000000000000003"));

        var result = StartContainers();

        result.AssertSucceeded();
        foreach (var container in new[] { unlabelled, mismatched, otherScenario })
            Assert.Equal("false", await Inspect(container, "{{.State.Running}}"));
    }

    [Fact]
    public async Task AContainerThatCannotStartIsReportedAndTheOthersStillStart()
    {
        var broken = await Create(_prefix + "-i0000000000000001", Label("i0000000000000001"), "--entrypoint", "/missing");
        var widget = await StoppedWidget("i0000000000000002");

        var result = StartContainers();

        result.AssertSucceeded();
        Assert.Contains("could not start " + broken, result.Output.ReplaceLineEndings(""), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("true", await Inspect(widget, "{{.State.Running}}"));
    }

    [Fact]
    public void AnUnreachablePodmanFailsThePreparation()
    {
        var result = PowerShellScript.Run("scripts/Start-ScenarioContainers.ps1",
            "-Podman", PodmanFixture.Executable, "-Connection", "myshell-no-such-connection", "-ResourcePrefix", _prefix);

        Assert.NotEqual(0, result.Code);
        Assert.Contains("Could not list", result.Output);
    }

    private Task<string> StoppedWidget(string installation) => Create(_prefix + "-" + installation, Label(installation));

    private static string Label(string installation) => "--label=" + OwnershipLabels.Installation + "=" + installation;

    private async Task<string> Create(string name, params string[] options)
    {
        _created.Add(name);
        await PodmanFixture.Require(["create", "--name", name, .. options, Image]);
        return name;
    }

    private static async Task<string> Inspect(string container, string format)
    {
        var result = await PodmanFixture.Run("container", "inspect", container, "--format", format);
        Assert.True(result.Code == 0, result.Output);
        return result.Output.Trim();
    }

    private ScriptResult StartContainers() => PowerShellScript.Run("scripts/Start-ScenarioContainers.ps1",
        "-Podman", PodmanFixture.Executable, "-Connection", PodmanFixture.Connection, "-ResourcePrefix", _prefix);
}
