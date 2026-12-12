using System.Text;
using MyShell.WidgetContracts;
using Reqnroll;
using Runtime.Acceptance.Support;
using Xunit;

namespace Runtime.Acceptance.Steps;

/// <summary>Event delivery, Bootstrap: the runtime relays a consumer's snapshot request to its source's declared route.</summary>
[Binding, Scope(Tag = "snapshots")]
public sealed class SnapshotRelaySteps(RuntimeWorld world)
{
    private static readonly WidgetEvents CalendarEvents = new(["calendar.created", "calendar.changed", "calendar.retired"], [], WidgetBackend.SnapshotPath);
    private WidgetBackend? _backend;
    private byte[]? _reply;

    [AfterScenario]
    public async Task StopBackend()
    {
        if (_backend is not null) await _backend.DisposeAsync();
    }

    [Given("{string} publishing calendar events with a snapshot is ready")]
    public async Task GivenAReadySource(string id)
    {
        Directory.CreateDirectory(world.Approved);
        _backend = await WidgetBackend.Start();
        await world.PublishWithEvents(id, CalendarEvents, _backend);
        await world.Start();
        await world.Until(id, "ready");
    }

    [Given("the runtime is running with no widgets")]
    public async Task GivenAnEmptyRuntime()
    {
        Directory.CreateDirectory(world.Approved);
        await world.Start();
    }

    [Given("{string} cannot serve its snapshot")]
    public void GivenTheSnapshotFails(string id) => _backend!.FailSnapshot = true;

    [When("a consumer asks for the snapshot of {string}")]
    public async Task WhenAConsumerAsks(string id) => _reply = await world.Endpoints!.ReadSnapshot(id, 1, CancellationToken.None);

    [When("a consumer asks for page {int} of the snapshot of {string}")]
    public async Task WhenAConsumerAsksForAPage(int page, string id) => _reply = await world.Endpoints!.ReadSnapshot(id, page, CancellationToken.None);

    [Then("{string} was asked for page {int} of its snapshot")]
    public void ThenTheSourceWasAskedForThePage(string id, int page) => Assert.Equal(page.ToString(System.Globalization.CultureInfo.InvariantCulture), _backend!.SnapshotPage);

    [Then("the reply is the snapshot {string} serves")]
    public void ThenTheReplyIsTheSnapshot(string id) => Assert.Equal(WidgetBackend.Snapshot, Encoding.UTF8.GetString(_reply!));

    [Then("the reply says to wait")]
    public void ThenTheReplySaysToWait() => Assert.Null(_reply);

    [Then("the snapshot relay for {string} is diagnosable")]
    public void ThenTheRelayIsDiagnosable(string id) =>
        Assert.Contains(world.Registry.Read().Logs, log => log.Id == id && log.Message == "Snapshot relayed to a consumer");
}
