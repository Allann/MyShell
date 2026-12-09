using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using Reqnroll;
using Runtime.Acceptance.Support;
using Xunit;

namespace Runtime.Acceptance.Steps;

/// <summary>Event delivery, Install and uninstall: the runtime provisions the broker from each release's declared events.</summary>
[Binding, Scope(Tag = "events")]
public sealed class EventBrokerSteps(RuntimeWorld world)
{
    private static readonly WidgetEvents CalendarEvents = new(["calendar.created", "calendar.changed", "calendar.retired"], [], "/api/snapshot");
    private static readonly WidgetEvents OrganisationEvents = new(["orgUnit.created"], [new EventSubscription("calendars", ["calendar.*"])]);
    private IReadOnlyDictionary<string, string>? _originalEnvironment;

    private async Task<string> ContainerOf(string id) => (await world.Installation(id)).Container;

    [Given("an approved release {string} that publishes calendar events")]
    public async Task GivenAPublisher(string id)
    {
        Directory.CreateDirectory(world.Approved);
        await world.PublishWithEvents(id, CalendarEvents);
    }

    [Given("an approved release {string} that declares no events")]
    public async Task GivenAWidgetWithoutEvents(string id)
    {
        Directory.CreateDirectory(world.Approved);
        await world.Publish(id);
    }

    [Then("the runtime reports the broker as {string}")]
    public void ThenTheBrokerStateIs(string state) => Assert.Equal(state, world.Registry.Read().ToContract().Broker);

    [Given("the broker cannot be reached")]
    public void GivenTheBrokerIsUnreachable() => world.Broker.Unreachable = true;

    [Given("{string} publishing calendar events and {string} consuming them are installed")]
    public async Task GivenPublisherAndConsumer(string publisher, string consumer)
    {
        Directory.CreateDirectory(world.Approved);
        await world.PublishWithEvents(publisher, CalendarEvents);
        await world.PublishWithEvents(consumer, OrganisationEvents);
        await world.Start();
        await world.Until(publisher, "ready");
        await world.Until(consumer, "ready");
        Assert.Contains(world.Broker.Current.Users, user => user.Name == consumer);
    }

    [Given("{string} publishing calendar events is installed")]
    public async Task GivenPublisherInstalled(string id)
    {
        Directory.CreateDirectory(world.Approved);
        await world.PublishWithEvents(id, CalendarEvents);
        await world.Start();
        await world.Until(id, "ready");
        _originalEnvironment = world.Containers.Specs[await ContainerOf(id)].Environment;
    }

    [When("the runtime discovers the release")]
    public async Task WhenTheRuntimeDiscoversTheRelease()
    {
        await world.Start();
        await world.Rescan();
    }

    [When("the {string} approved release is removed")]
    public async Task WhenTheReleaseIsRemoved(string id)
    {
        Directory.Delete(world.FolderOf(id), true);
        for (var scan = 0; scan < 20 && (await world.Catalog.Installations(CancellationToken.None)).Any(record => record.Release.Manifest.Id == id); scan++)
            await world.Rescan();
        Assert.DoesNotContain(await world.Catalog.Installations(CancellationToken.None), record => record.Release.Manifest.Id == id);
    }

    [When("the runtime restarts")]
    public async Task WhenTheRuntimeRestarts()
    {
        var applied = world.Broker.Applied;
        await world.Restart();
        Assert.True(world.Broker.Applied > applied, "The restarted runtime did not apply the broker plan.");
    }

    [When("the broker can be reached again and a safety rescan completes")]
    public async Task WhenTheBrokerReturns()
    {
        world.Broker.Unreachable = false;
        await world.Rescan();
    }

    [Then("the broker holds a user and a stream for {string} before its container starts")]
    public async Task ThenProvisionedBeforeStart(string id)
    {
        await ThenTheBrokerHolds(id);
        var container = await ContainerOf(id);
        var provisioned = world.Effects.IndexOf(entry => entry.StartsWith("broker ", StringComparison.Ordinal) && entry[7..].Split(',').Contains(id));
        var started = world.Effects.IndexOf(entry => entry == "start " + container);
        Assert.True(provisioned >= 0 && provisioned < started, string.Join(" | ", world.Effects.Entries));
    }

    [Then("the broker holds a user and a stream for {string}")]
    public async Task ThenTheBrokerHolds(string id)
    {
        var user = Assert.Single(world.Broker.Current.Users, user => user.Name == id);
        Assert.Equal(world.Secrets.Password((await world.Installation(id)).Id), user.Password);
        Assert.Contains(id, world.Broker.Streams);
    }

    [Then("the {string} container joins the broker network with its own broker credentials")]
    public async Task ThenTheContainerJoins(string id)
    {
        var installation = await world.Installation(id);
        var spec = world.Containers.Specs[installation.Container];
        Assert.Equal(world.Broker.Network, spec.Network);
        Assert.Equal(EventNaming.BrokerUrl, spec.Environment[EventNaming.UrlVariable]);
        Assert.Equal(id, spec.Environment[EventNaming.UserVariable]);
        Assert.Equal(world.Secrets.Password(installation.Id), spec.Environment[EventNaming.PasswordVariable]);
    }

    [Then("{string} becomes ready")]
    public async Task ThenReady(string id) => await world.Until(id, "ready");

    [Then("the broker was never started")]
    public void ThenTheBrokerWasNeverStarted() => Assert.False(world.Broker.Started);

    [Then("the {string} container is started without broker access")]
    public async Task ThenNoBrokerAccess(string id)
    {
        var spec = world.Containers.Specs[await ContainerOf(id)];
        Assert.Null(spec.Network);
        Assert.DoesNotContain(spec.Environment.Keys, key => key.StartsWith("Events__", StringComparison.Ordinal));
    }

    [Then("the broker no longer holds a user or a consumer for {string}")]
    public void ThenTheConsumerIsGone(string id)
    {
        Assert.DoesNotContain(world.Broker.Current.Users, user => user.Name == id);
        Assert.DoesNotContain(world.Broker.Current.Consumers, consumer => consumer.Name == id);
    }

    [Then("the broker still holds the user and stream for {string}")]
    public async Task ThenThePublisherRemains(string id) => await ThenTheBrokerHolds(id);

    [Then("the broker plan is applied again with {string} and its original credentials")]
    public async Task ThenReappliedWithOriginalCredentials(string id)
    {
        await ThenTheBrokerHolds(id);
        Assert.Equal(_originalEnvironment![EventNaming.PasswordVariable], world.Broker.Current.Users.Single(user => user.Name == id).Password);
    }

    [Then("the broker problem is diagnosable")]
    public void ThenTheBrokerProblemIsDiagnosable() =>
        Assert.Contains(world.Registry.Read().Logs, log => log.Message.Contains("broker", StringComparison.OrdinalIgnoreCase));
}
