using System.Net;
using MyShell.WidgetContracts;
using Reqnroll;
using Runtime.Acceptance.Support;
using Xunit;

namespace Runtime.Acceptance.Steps;

/// <summary>
/// RH17: what developer tools show comes from the runtime snapshot, read here through the real host. How the tools
/// render it is covered by the Playwright tools.spec.ts.
/// </summary>
[Binding, Scope(Tag = "RH17")]
public sealed class ToolsHistorySteps(RuntimeWorld world)
{
    private const string Widget = "calculator";
    private HostedRuntime? _host;
    private WidgetBackend? _backend;
    private RuntimeSnapshot? _snapshot;

    [AfterScenario]
    public async Task Stop()
    {
        if (_host is not null) await _host.DisposeAsync();
        if (_backend is not null) await _backend.DisposeAsync();
    }

    /// <summary>The widget's interactions, which must appear in this order with non-decreasing timestamps.</summary>
    private void AssertExplained(params string[] messages)
    {
        var logs = _snapshot!.Logs.Where(log => log.Id == Widget).ToList();
        var position = -1;
        foreach (var message in messages)
        {
            var next = logs.FindIndex(position + 1, log => log.Message == message);
            Assert.True(next > position, $"'{message}' is missing or out of order in: {string.Join(" | ", logs.Select(log => log.Message))}");
            position = next;
        }
        Assert.All(logs, log => Assert.NotEqual(default, log.At));
        Assert.Equal(logs.Select(log => log.At).Order(), logs.Select(log => log.At));
    }

    [Given("a widget has been detected, validated, imported, started and made ready")]
    public async Task GivenAWidgetWasMadeReady()
    {
        _backend = await WidgetBackend.Start();
        await world.PublishWithBackend(Widget, _backend);
        _host = HostedRuntime.Start(world);
        await _host.Until(Widget, "ready");
    }

    [When("developer tools are opened")]
    public async Task WhenDeveloperToolsAreOpened() => _snapshot = await _host!.Snapshot();

    [Then("they show widget identity, title, version, origin and lifecycle state")]
    public async Task ThenTheyShowIdentityAndState()
    {
        var status = _snapshot!.Widgets.Single(widget => widget.Id == Widget);
        var installation = await world.Installation(Widget);
        Assert.Equal((Widget, "Widget " + Widget, "1.0.0", installation.Origin, "ready"), (status.Id, status.Title, status.Version, status.Origin, status.State));
    }

    [Then("they show owned container and image identities, release path, manifest and contributions")]
    public async Task ThenTheyShowResourcesAndContributions()
    {
        var status = _snapshot!.Widgets.Single(widget => widget.Id == Widget);
        var installation = await world.Installation(Widget);
        Assert.Equal((installation.Container, installation.OwnedImage, world.FolderOf(Widget)), (status.Container, status.Image, status.ReleasePath));
        Assert.True(WidgetContractJson.SameManifest(RuntimeWorld.WithCapability(Widget), status.Manifest));
        Assert.Equal(RuntimeWorld.Capability, Assert.Single(status.Manifest!.Capabilities).Id);
        Assert.Single(status.Manifest.Views);
    }

    [Then("timestamped interactions explain detection, hashing, import, start and readiness")]
    public void ThenInteractionsExplainInstallation() => AssertExplained(
        "Release detected", "SHA-256 verified before local copy", "SHA-256 verified after local copy",
        "Image imported", "Container started; waiting for readiness", "Widget ready");

    [When("an action fails and the widget is removed")]
    public async Task WhenAnActionFailsAndTheWidgetIsRemoved()
    {
        _backend!.FailActions = true;
        using var failed = await _host!.Client.SendAsync(HostedRuntime.AsShell(HttpMethod.Post, $"/api/widgets/{Widget}/capabilities/{RuntimeWorld.Capability}"));
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Directory.Delete(world.FolderOf(Widget), true);
        await _host.Until(Widget, "removed");
        _snapshot = await _host.Snapshot();
    }

    [Then("timestamped interactions explain the action outcome, removal, cleanup and errors")]
    public void ThenInteractionsExplainTheFailureAndRemoval() => AssertExplained(
        "Widget ready", "Capability invoked: " + RuntimeWorld.Capability, $"Capability completed: {RuntimeWorld.Capability} (500)",
        "Release removed; container cleanup starting", "Container cleanup complete", "Widget removed; image-tag cleanup complete");
}
