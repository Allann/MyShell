using System.Text.Json.Nodes;
using MyShell.Runtime.Domain;
using MyShell.Runtime.Infrastructure;
using MyShell.WidgetContracts;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using NATS.Net;
using Xunit;

namespace Runtime.Infrastructure.Tests;

/// <summary>The runtime's broker in real Podman (event delivery: Broker, Install and uninstall, AC-5, AC-6).</summary>
public sealed class PodmanEventBrokerTests : IAsyncLifetime
{
    private readonly string prefix = "myshell-broker-test-" + Guid.NewGuid().ToString("N")[..10];
    private readonly string folder = Directory.CreateTempSubdirectory("myshell-broker-").FullName;
    private FileBrokerSecrets secrets = null!;
    private PodmanEventBroker broker = null!;

    private static WidgetManifest Manifest(string id, WidgetEvents events) => new(2, id, id, "1.0.0", [new WidgetView("main", id, "/", [])], [], events);
    private static readonly WidgetManifest Calendars = Manifest("calendars", new(["calendar.created"], [], "/api/snapshot"));
    private static readonly WidgetManifest Organisation = Manifest("organisation", new(["orgUnit.created"], [new EventSubscription("calendars", ["calendar.*"])]));
    private static readonly InstallationId CalendarsInstallation = new("i00000000000000c1");
    private static readonly InstallationId OrganisationInstallation = new("i00000000000000c2");

    private BrokerPlan Plan(params (WidgetManifest Manifest, InstallationId Installation)[] installed) =>
        BrokerPlan.For(installed.Select(i => new BrokerMember(i.Manifest, secrets.Password(i.Installation))));

    public Task InitializeAsync()
    {
        secrets = new FileBrokerSecrets(Path.Combine(folder, "broker.secret"));
        broker = new PodmanEventBroker(PodmanHelper.Options, prefix, secrets.Admin);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await PodmanHelper.Execute("rm", "--force", "--ignore", prefix + "-broker");
        await PodmanHelper.Execute("volume", "rm", "--force", prefix + "-broker");
        await PodmanHelper.Execute("network", "rm", "--force", prefix + "-events");
        try { Directory.Delete(folder, true); } catch (IOException) { }
    }

    private async Task<string> LoopbackUrl() => "nats://" + (await PodmanHelper.Run("port", prefix + "-broker", "4222/tcp")).Trim().Split('\n')[0].Trim();

    private async Task<NatsClient> Connect(string user, string password) => new(new NatsOpts
    {
        Url = await LoopbackUrl(), AuthOpts = new NatsAuthOpts { Username = user, Password = password },
        InboxPrefix = user == "admin" ? "_INBOX" : EventNaming.InboxPrefix(user),
        ConnectTimeout = TimeSpan.FromSeconds(2), RequestTimeout = TimeSpan.FromSeconds(5),
    });

    private Task<NatsClient> Admin() => Connect("admin", secrets.Admin);

    private static async Task Until(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Condition not met in time");
            await Task.Delay(200);
        }
    }

    private async Task<bool> CanPublish(string user, InstallationId installation, string subject)
    {
        await using var client = await Connect(user, secrets.Password(installation));
        try { (await client.CreateJetStreamContext().PublishAsync(subject, "{}"u8.ToArray())).EnsureSuccess(); return true; }
        catch (Exception error) when (error is NatsException or NatsJSException) { return false; }
    }

    private async Task<string[]> Consumers(string stream)
    {
        await using var admin = await Admin();
        var names = new List<string>();
        await foreach (var name in admin.CreateJetStreamContext().ListConsumerNamesAsync(stream)) names.Add(name);
        return [.. names.Order()];
    }

    [Fact]
    public async Task With_no_widget_declaring_events_no_broker_is_started()
    {
        await broker.Apply(BrokerPlan.For([]), CancellationToken.None);
        Assert.Equal(1, (await PodmanHelper.Execute("container", "exists", prefix + "-broker")).Code);
    }

    [Fact]
    public async Task Applying_a_plan_starts_the_pinned_broker_on_its_own_network_reachable_only_on_loopback()
    {
        await broker.Apply(Plan((Calendars, CalendarsInstallation)), CancellationToken.None);

        var inspected = JsonNode.Parse(await PodmanHelper.Run("container", "inspect", prefix + "-broker"))!.AsArray().Single()!;
        Assert.True(inspected["State"]!["Running"]!.GetValue<bool>());
        Assert.EndsWith("@" + PodmanEventBroker.Image.Split('@')[1], inspected["ImageName"]!.GetValue<string>());
        Assert.Equal(prefix, inspected["Config"]!["Labels"]![PodmanEventBroker.OwnershipLabel]!.GetValue<string>());
        Assert.Contains("broker", inspected["NetworkSettings"]!["Networks"]![broker.Network]!["Aliases"]!.AsArray().Select(a => a!.GetValue<string>()));
        Assert.All(inspected["NetworkSettings"]!["Ports"]!["4222/tcp"]!.AsArray(), binding => Assert.Equal("127.0.0.1", binding!["HostIp"]!.GetValue<string>()));
        Assert.Equal(prefix + "-events", broker.Network);
    }

    [Fact]
    public async Task Each_widget_gets_its_user_stream_and_consumers_and_may_use_only_its_own()
    {
        await broker.Apply(Plan((Calendars, CalendarsInstallation), (Organisation, OrganisationInstallation)), CancellationToken.None);

        Assert.True(await CanPublish("calendars", CalendarsInstallation, "calendars.calendar.created"));
        Assert.False(await CanPublish("calendars", CalendarsInstallation, "organisation.orgUnit.created"));
        Assert.Equal(["organisation"], await Consumers("calendars"));

        await using var organisation = await Connect("organisation", secrets.Password(OrganisationInstallation));
        var consumer = await organisation.CreateJetStreamContext().GetConsumerAsync("calendars", "organisation");
        Assert.Equal(["calendars.calendar.*"], consumer.Info.Config.FilterSubjects);
        var read = 0;
        await foreach (var message in consumer.FetchAsync<byte[]>(new NatsJSFetchOpts { MaxMsgs = 1, Expires = TimeSpan.FromSeconds(2) })) { await message.AckAsync(); read++; }
        Assert.Equal(1, read);
    }

    [Fact]
    public async Task Snapshot_requests_are_answered_once_the_broker_runs_with_wait_until_the_source_can_serve_then_its_snapshot()
    {
        var asked = new List<(string, int)>();
        Task<byte[]?> Read(string source, int page, CancellationToken ct)
        {
            lock (asked) asked.Add((source, page));
            return Task.FromResult(asked.Count == 1 ? null : """{"position":3}"""u8.ToArray());
        }
        using var stop = new CancellationTokenSource();
        // Serving starts with the runtime, before any widget declaring events has started the broker.
        var serving = broker.ServeSnapshots(Read, stop.Token);
        await broker.Apply(Plan((Calendars, CalendarsInstallation), (Organisation, OrganisationInstallation)), CancellationToken.None);
        await using var organisation = await Connect("organisation", secrets.Password(OrganisationInstallation));

        NatsMsg<byte[]> reply = default;
        // Until serving has subscribed there are no responders, reported either way by the client.
        await Until(async () =>
        {
            try { reply = await organisation.Connection.RequestAsync<byte[], byte[]>(EventNaming.SnapshotSubject("calendars"), []); }
            catch (NatsNoRespondersException) { return false; }
            return !reply.HasNoResponders;
        });
        Assert.Equal(EventNaming.SnapshotWaiting, reply.Headers?[EventNaming.SnapshotStatusHeader].ToString());
        reply = await organisation.Connection.RequestAsync<byte[], byte[]>(EventNaming.SnapshotSubject("calendars"), EventNaming.SnapshotRequest(2));
        Assert.Equal("""{"position":3}""", System.Text.Encoding.UTF8.GetString(reply.Data!));
        // An empty request asks for the first page; a paged consumer names the page it wants.
        Assert.Equal([("calendars", 1), ("calendars", 2)], asked);

        // A widget may ask only for the snapshots of sources it consumes.
        await Assert.ThrowsAnyAsync<NatsException>(async () => await organisation.Connection.RequestAsync<byte[], byte[]>(EventNaming.SnapshotSubject("people"), [],
            replyOpts: new NatsSubOpts { Timeout = TimeSpan.FromSeconds(2) }));
        await stop.CancelAsync();
        await serving;
    }

    [Fact]
    public async Task Watching_sees_each_published_event_envelope_but_no_runtime_traffic_and_nothing_misattributed()
    {
        var observed = new System.Collections.Concurrent.ConcurrentQueue<ObservedEvent>();
        using var stop = new CancellationTokenSource();
        // Watching starts with the runtime, before any widget declaring events has started the broker.
        var watching = broker.WatchEvents(observed.Enqueue, stop.Token);
        await broker.Apply(Plan((Calendars, CalendarsInstallation), (Organisation, OrganisationInstallation)), CancellationToken.None);
        await using var calendars = await Connect("calendars", secrets.Password(CalendarsInstallation));
        await using var organisation = await Connect("organisation", secrets.Password(OrganisationInstallation));
        var js = calendars.CreateJetStreamContext();
        static byte[] Envelope(Guid id, string source, long sequence) => System.Text.Encoding.UTF8.GetBytes(
            $$$"""{"specversion":"1.0","id":"{{{id}}}","source":"{{{source}}}","type":"calendar.created","time":"2026-12-09T01:00:00.0000000+00:00","datacontenttype":"application/json","sequence":{{{sequence}}},"data":{"name":"Payroll secret"}}""");

        // Until the watch has subscribed, publish a probe event and wait to see it.
        var probe = Guid.NewGuid();
        await Until(async () =>
        {
            (await js.PublishAsync("calendars.calendar.created", Envelope(probe, "calendars", 1), opts: new NatsJSPubOpts { MsgId = Guid.NewGuid().ToString() })).EnsureSuccess();
            await Task.Delay(200);
            return observed.Any(e => e.Id == probe);
        });
        observed.Clear();

        var id = Guid.NewGuid();
        await organisation.Connection.PublishAsync("_MYSHELL.snapshot.calendars", Array.Empty<byte>());
        (await js.PublishAsync("calendars.calendar.created", "not an event"u8.ToArray())).EnsureSuccess();
        (await js.PublishAsync("calendars.calendar.created", Envelope(Guid.NewGuid(), "organisation", 7))).EnsureSuccess();
        (await js.PublishAsync("calendars.calendar.created", Envelope(id, "calendars", 2))).EnsureSuccess();

        await Until(() => Task.FromResult(observed.Any(e => e.Id == id)));
        var seen = Assert.Single(observed);
        Assert.Equal((new DateTimeOffset(2026, 12, 9, 1, 0, 0, TimeSpan.Zero), "calendars", "calendar.created", 2L), (seen.Time, seen.Source, seen.Type, seen.Sequence));
        await stop.CancelAsync();
        await watching;
    }

    [Fact]
    public async Task Removing_a_consumer_widget_drops_its_user_and_consumers_and_leaves_the_publisher_untouched()
    {
        await broker.Apply(Plan((Calendars, CalendarsInstallation), (Organisation, OrganisationInstallation)), CancellationToken.None);
        Assert.True(await CanPublish("calendars", CalendarsInstallation, "calendars.calendar.created"));

        await broker.Apply(Plan((Calendars, CalendarsInstallation)), CancellationToken.None);

        Assert.Empty(await Consumers("calendars"));
        await Until(async () =>
        {
            await using var removed = await Connect("organisation", secrets.Password(OrganisationInstallation));
            try { await removed.ConnectAsync(); return false; } catch (NatsException) { return true; }
        });
        Assert.True(await CanPublish("calendars", CalendarsInstallation, "calendars.calendar.created"));
        await using var admin = await Admin();
        Assert.Equal(2L, (long)(await admin.CreateJetStreamContext().GetStreamAsync("calendars")).Info.State.Messages);
    }

    [Fact]
    public async Task A_consumer_of_a_widget_not_yet_installed_gets_its_consumer_once_the_source_installs()
    {
        await broker.Apply(Plan((Organisation, OrganisationInstallation)), CancellationToken.None);
        await using (var admin = await Admin())
            await Assert.ThrowsAsync<NatsJSApiException>(() => admin.CreateJetStreamContext().GetStreamAsync("calendars").AsTask());

        await broker.Apply(Plan((Organisation, OrganisationInstallation), (Calendars, CalendarsInstallation)), CancellationToken.None);
        Assert.Equal(["organisation"], await Consumers("calendars"));
    }

    [Fact]
    public async Task A_stopped_broker_is_started_again_with_its_retained_events()
    {
        await broker.Apply(Plan((Calendars, CalendarsInstallation)), CancellationToken.None);
        Assert.True(await CanPublish("calendars", CalendarsInstallation, "calendars.calendar.created"));
        await PodmanHelper.Run("stop", "--time", "1", prefix + "-broker");

        // A restarted runtime applies its plan again.
        await new PodmanEventBroker(PodmanHelper.Options, prefix, new FileBrokerSecrets(Path.Combine(folder, "broker.secret")).Admin)
            .Apply(Plan((Calendars, CalendarsInstallation)), CancellationToken.None);

        await using var admin = await Admin();
        Assert.Equal(1L, (long)(await admin.CreateJetStreamContext().GetStreamAsync("calendars")).Info.State.Messages);
    }

    [Fact]
    public async Task A_container_with_the_brokers_name_that_this_runtime_does_not_own_is_left_untouched()
    {
        await PodmanHelper.Run("create", "--name", prefix + "-broker", PodmanEventBroker.Image);
        await Assert.ThrowsAsync<InvalidOperationException>(() => broker.Apply(Plan((Calendars, CalendarsInstallation)), CancellationToken.None));
        var inspected = JsonNode.Parse(await PodmanHelper.Run("container", "inspect", prefix + "-broker"))!.AsArray().Single()!;
        Assert.False(inspected["State"]!["Running"]!.GetValue<bool>());
    }

    [Fact]
    public void Broker_passwords_are_stable_per_installation_distinct_between_installations_and_survive_a_restart()
    {
        var reopened = new FileBrokerSecrets(Path.Combine(folder, "broker.secret"));
        Assert.Equal(secrets.Password(CalendarsInstallation), reopened.Password(CalendarsInstallation));
        Assert.Equal(secrets.Admin, reopened.Admin);
        Assert.NotEqual(secrets.Password(CalendarsInstallation), secrets.Password(OrganisationInstallation));
        Assert.NotEqual(secrets.Admin, secrets.Password(CalendarsInstallation));
        Assert.Matches("^[0-9a-f]{64}$", secrets.Password(CalendarsInstallation));
        Assert.NotEqual(secrets.Admin, new FileBrokerSecrets(Path.Combine(folder, "other.secret")).Admin);
    }
}
