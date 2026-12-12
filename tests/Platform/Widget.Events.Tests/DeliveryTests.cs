using Xunit;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using MyShell.EventDelivery;
using MyShell.WidgetContracts;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Net;

namespace Widget.Events.Tests;

/// <summary>Event delivery against a real, pinned NATS JetStream server (event delivery: Delivery, AC-3, AC-4, AC-5).</summary>
public sealed class DeliveryTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("myshell-events-").FullName;
    private static readonly DateTimeOffset At = new(2026, 12, 9, 1, 0, 0, TimeSpan.Zero);

    private Func<SqliteConnection> Database(string name)
    {
        var path = Path.Combine(folder, name + ".db");
        return () => new SqliteConnection($"Data Source={path};Pooling=False");
    }

    private static async Task AppendAsync(Func<SqliteConnection> open, params string[] names)
    {
        await using var connection = open(); await connection.OpenAsync();
        await SqliteOutbox.EnsureAsync(connection, null);
        foreach (var name in names)
        {
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync();
            await SqliteOutbox.AppendAsync(connection, transaction, "calendar.created", JsonSerializer.Serialize(new { name }), At);
            await transaction.CommitAsync();
        }
    }

    private static async Task<int> PendingCountAsync(Func<SqliteConnection> open)
    {
        await using var connection = open(); await connection.OpenAsync();
        return (await SqliteOutbox.PendingAsync(connection, 100)).Count;
    }

    [Fact]
    public async Task The_relay_publishes_pending_events_in_order_as_cloud_events_on_the_publishers_subjects()
    {
        await using var broker = await NatsBroker.StartAsync(new BrokerUser("calendars"));
        await broker.CreateStreamAsync("calendars");
        var calendars = Database("calendars");
        await AppendAsync(calendars, "Workshop", "Office", "Depot");

        await using var client = broker.As("calendars");
        Assert.Equal(3, await new OutboxRelay("calendars", calendars).PublishPendingAsync(client.CreateJetStreamContext(), CancellationToken.None));

        var messages = await broker.MessagesAsync("calendars");
        Assert.Equal(["Workshop", "Office", "Depot"], messages.Select(m => m.Data.GetProperty("name").GetString()));
        Assert.Equal([1L, 2L, 3L], messages.Select(m => m.Sequence));
        Assert.All(messages, m => { Assert.Equal("calendars", m.Source); Assert.Equal("calendar.created", m.Type); Assert.Equal(At, m.Time); Assert.Equal(7, m.Id.Version); });
        Assert.Equal(0, await PendingCountAsync(calendars));
    }

    [Fact]
    public async Task While_the_broker_is_down_events_stay_pending_and_are_delivered_in_order_once_it_returns()
    {
        await using var broker = await NatsBroker.StartAsync(new BrokerUser("calendars"));
        await broker.CreateStreamAsync("calendars");
        var calendars = Database("calendars");
        var relay = new OutboxRelay("calendars", calendars);
        await AppendAsync(calendars, "Workshop");
        await using (var client = broker.As("calendars")) await relay.PublishPendingAsync(client.CreateJetStreamContext(), CancellationToken.None);

        await broker.StopAsync();
        await AppendAsync(calendars, "Office", "Depot");
        await using (var client = broker.As("calendars"))
            await Assert.ThrowsAnyAsync<Exception>(() => relay.PublishPendingAsync(client.CreateJetStreamContext(), CancellationToken.None));
        Assert.Equal(2, await PendingCountAsync(calendars));

        await broker.StartAgainAsync();
        await using (var client = broker.As("calendars"))
            Assert.Equal(2, await relay.PublishPendingAsync(client.CreateJetStreamContext(), CancellationToken.None));
        Assert.Equal(["Workshop", "Office", "Depot"], (await broker.MessagesAsync("calendars")).Select(m => m.Data.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task An_event_the_broker_does_not_acknowledge_stays_pending_and_blocks_later_ones()
    {
        // No stream: JetStream cannot store the event, so nothing is acknowledged and order is kept.
        await using var broker = await NatsBroker.StartAsync(new BrokerUser("calendars"));
        var calendars = Database("calendars");
        await AppendAsync(calendars, "Workshop", "Office");
        await using var client = broker.As("calendars");
        await Assert.ThrowsAnyAsync<Exception>(() => new OutboxRelay("calendars", calendars).PublishPendingAsync(client.CreateJetStreamContext(), CancellationToken.None));
        Assert.Equal(2, await PendingCountAsync(calendars));
    }

    [Fact]
    public async Task Republishing_an_event_acknowledged_but_not_yet_marked_sent_stores_it_once()
    {
        await using var broker = await NatsBroker.StartAsync(new BrokerUser("calendars"));
        await broker.CreateStreamAsync("calendars");
        var calendars = Database("calendars");
        await AppendAsync(calendars, "Workshop");
        await using var client = broker.As("calendars");
        var relay = new OutboxRelay("calendars", calendars);
        await relay.PublishPendingAsync(client.CreateJetStreamContext(), CancellationToken.None);
        await using (var connection = calendars()) { await connection.OpenAsync(); await using var reset = connection.CreateCommand(); reset.CommandText = "UPDATE event_outbox SET sent = 0"; await reset.ExecuteNonQueryAsync(); }

        await relay.PublishPendingAsync(client.CreateJetStreamContext(), CancellationToken.None);

        Assert.Single(await broker.MessagesAsync("calendars"));
        Assert.Equal(0, await PendingCountAsync(calendars));
    }

    private sealed class Replica(Func<SqliteConnection> open)
    {
        public async Task EnsureAsync()
        {
            await using var connection = open(); await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE IF NOT EXISTS applied (name TEXT NOT NULL)";
            await command.ExecuteNonQueryAsync();
        }

        public int Failures { get; set; }

        public async Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CloudEvent received, CancellationToken ct)
        {
            if (Failures > 0) { Failures--; throw new InvalidOperationException("Replica unavailable"); }
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO applied(name) VALUES ($name)";
            command.Parameters.AddWithValue("$name", received.Data.GetProperty("name").GetString());
            await command.ExecuteNonQueryAsync(ct);
        }

        public async Task<string[]> AppliedAsync()
        {
            await using var connection = open(); await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM applied ORDER BY rowid";
            await using var reader = await command.ExecuteReaderAsync();
            var names = new List<string>();
            while (await reader.ReadAsync()) names.Add(reader.GetString(0));
            return [.. names];
        }
    }

    /// <summary>Organisation's side of a snapshot: the names every page holds, applied inside the bootstrap transaction.</summary>
    private static async Task ApplySnapshotAsync(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<JsonElement> pages, CancellationToken ct)
    {
        foreach (var name in pages.SelectMany(page => page.GetProperty("names").EnumerateArray()))
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO applied(name) VALUES ($name)";
            command.Parameters.AddWithValue("$name", "snapshot:" + name.GetString());
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>
    /// Answers snapshot requests for a source as the runtime does: "waiting" for the first <paramref name="waits"/> requests,
    /// then the body. With <paramref name="pages"/>, each request gets the page it names, or "waiting" when that returns null.
    /// </summary>
    private sealed class SnapshotResponder : IAsyncDisposable
    {
        private readonly NatsClient admin;
        private readonly CancellationTokenSource stop = new();
        private readonly Task serving;
        public int Requests;
        public readonly System.Collections.Concurrent.ConcurrentQueue<int> Pages = new();

        public SnapshotResponder(NatsBroker broker, string source, object body, int waits = 0)
            : this(broker, source, _ => body, waits) { }

        public SnapshotResponder(NatsBroker broker, string source, Func<int, object?> pages, int waits = 0)
        {
            admin = broker.Admin();
            var ready = new TaskCompletionSource();
            serving = Task.Run(async () =>
            {
                await using var subscription = await admin.Connection.SubscribeCoreAsync<byte[]>(EventNaming.SnapshotSubject(source), cancellationToken: stop.Token);
                ready.SetResult();
                await foreach (var request in subscription.Msgs.ReadAllAsync(stop.Token))
                {
                    var page = EventNaming.SnapshotPage(request.Data ?? []);
                    Pages.Enqueue(page);
                    var body = Interlocked.Increment(ref Requests) <= waits ? null : pages(page);
                    if (body is null)
                        await request.ReplyAsync(Array.Empty<byte>(), headers: new NatsHeaders { [EventNaming.SnapshotStatusHeader] = EventNaming.SnapshotWaiting });
                    else
                        await request.ReplyAsync(JsonSerializer.SerializeToUtf8Bytes(body));
                }
            });
            Ready = ready.Task;
        }

        public Task Ready { get; }

        public async ValueTask DisposeAsync()
        {
            await stop.CancelAsync();
            try { await serving; } catch (OperationCanceledException) { }
            await admin.DisposeAsync();
            stop.Dispose();
        }
    }

    private static async Task Until(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Condition not met in time");
            await Task.Delay(100);
        }
    }

    private async Task<(NatsBroker Broker, Func<SqliteConnection> Organisation, Replica Replica)> PublisherAndConsumerAsync(TimeSpan? ackWait = null)
    {
        var broker = await NatsBroker.StartAsync(new BrokerUser("calendars"), new BrokerUser("organisation", "calendars"));
        await broker.CreateStreamAsync("calendars");
        await broker.CreateConsumerAsync("calendars", "organisation", ["calendar.*"], ackWait);
        var organisation = Database("organisation");
        var replica = new Replica(organisation);
        await replica.EnsureAsync();
        return (broker, organisation, replica);
    }

    private async Task PublishAsync(NatsBroker broker, params string[] names)
    {
        var calendars = Database("calendars");
        await AppendAsync(calendars, names);
        await using var client = broker.As("calendars");
        await new OutboxRelay("calendars", calendars).PublishPendingAsync(client.CreateJetStreamContext(), CancellationToken.None);
    }

    [Fact]
    public async Task A_consumer_applies_each_event_once_in_order_and_acknowledges_it()
    {
        var (broker, organisation, replica) = await PublisherAndConsumerAsync();
        await using var _ = broker;
        await PublishAsync(broker, "Workshop", "Office");
        var consumer = new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync);
        await using var client = broker.As("organisation");
        using var stop = new CancellationTokenSource();
        var running = consumer.RunAsync(client.CreateJetStreamContext(), stop.Token);

        await Until(async () => (await replica.AppliedAsync()).Length == 2 && await broker.PendingAcknowledgementsAsync("calendars", "organisation") == 0);
        Assert.Equal(["Workshop", "Office"], await replica.AppliedAsync());
        await stop.CancelAsync(); await running;
    }

    [Fact]
    public async Task A_duplicate_delivery_changes_nothing()
    {
        var (broker, organisation, replica) = await PublisherAndConsumerAsync();
        await using var _ = broker;
        await PublishAsync(broker, "Workshop");
        var received = Assert.Single(await broker.MessagesAsync("calendars"));
        var consumer = new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync);

        Assert.True(await consumer.ApplyAsync(received, CancellationToken.None));
        Assert.False(await consumer.ApplyAsync(received, CancellationToken.None));
        Assert.Equal(["Workshop"], await replica.AppliedAsync());
    }

    [Fact]
    public async Task A_crash_after_commit_but_before_acknowledgement_leaves_exactly_one_effect()
    {
        var (broker, organisation, replica) = await PublisherAndConsumerAsync(ackWait: TimeSpan.FromSeconds(1));
        await using var _ = broker;
        await PublishAsync(broker, "Workshop");
        await using var client = broker.As("organisation");

        // The first run commits, then "crashes" before acknowledging.
        using (var crash = new CancellationTokenSource())
        {
            var crashing = new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync) { BeforeAcknowledge = _ => crash.CancelAsync() };
            await crashing.RunAsync(client.CreateJetStreamContext(), crash.Token);
        }
        Assert.Equal(["Workshop"], await replica.AppliedAsync());
        Assert.Equal(1UL, await broker.PendingAcknowledgementsAsync("calendars", "organisation"));

        using var stop = new CancellationTokenSource();
        var running = new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync).RunAsync(client.CreateJetStreamContext(), stop.Token);
        await Until(async () => await broker.PendingAcknowledgementsAsync("calendars", "organisation") == 0);
        Assert.Equal(["Workshop"], await replica.AppliedAsync());
        await stop.CancelAsync(); await running;
    }

    [Fact]
    public async Task An_event_that_fails_to_apply_is_not_recorded_and_is_delivered_again()
    {
        var (broker, organisation, replica) = await PublisherAndConsumerAsync();
        await using var _ = broker;
        replica.Failures = 1;
        await PublishAsync(broker, "Workshop");
        await using var client = broker.As("organisation");
        using var stop = new CancellationTokenSource();
        var running = new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync) { RetryDelay = TimeSpan.FromMilliseconds(100) }
            .RunAsync(client.CreateJetStreamContext(), stop.Token);

        await Until(async () => (await replica.AppliedAsync()).Length == 1 && await broker.PendingAcknowledgementsAsync("calendars", "organisation") == 0);
        Assert.Equal(0, replica.Failures);
        Assert.Equal(["Workshop"], await replica.AppliedAsync());
        await stop.CancelAsync(); await running;
    }

    [Fact]
    public async Task Events_at_or_below_a_bootstrapped_position_are_skipped()
    {
        var (broker, organisation, replica) = await PublisherAndConsumerAsync();
        await using var _ = broker;
        await PublishAsync(broker, "Workshop", "Office", "Depot");
        var consumer = new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync);
        await consumer.BootstrappedAsync(2, CancellationToken.None);

        foreach (var received in await broker.MessagesAsync("calendars")) await consumer.ApplyAsync(received, CancellationToken.None);

        Assert.Equal(["Depot"], await replica.AppliedAsync());
        Assert.Equal(2, await consumer.PositionAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_consumer_bootstraps_once_from_the_relayed_snapshot_waiting_until_it_is_available_then_applies_only_later_events()
    {
        var (broker, organisation, replica) = await PublisherAndConsumerAsync();
        await using var _ = broker;
        await PublishAsync(broker, "Workshop", "Office", "Depot");
        await using var client = broker.As("organisation");
        await using (var responder = new SnapshotResponder(broker, "calendars", new { position = 2, names = new[] { "Workshop", "Office" } }, waits: 1))
        {
            await responder.Ready;
            using var stop = new CancellationTokenSource();
            var running = new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync) { Bootstrap = ApplySnapshotAsync, RetryDelay = TimeSpan.FromMilliseconds(100) }
                .RunAsync(client.CreateJetStreamContext(), stop.Token);

            await Until(async () => (await replica.AppliedAsync()).Length == 3 && await broker.PendingAcknowledgementsAsync("calendars", "organisation") == 0);
            Assert.Equal(["snapshot:Workshop", "snapshot:Office", "Depot"], await replica.AppliedAsync());
            Assert.Equal(2, responder.Requests);
            await stop.CancelAsync(); await running;
        }

        // A restarted consumer that has bootstrapped already never asks again.
        await using var silent = new SnapshotResponder(broker, "calendars", new { position = 0, names = new[] { "Again" } });
        await silent.Ready;
        await PublishAsync(broker, "Annex");
        using var again = new CancellationTokenSource();
        var restarted = new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync) { Bootstrap = ApplySnapshotAsync }
            .RunAsync(client.CreateJetStreamContext(), again.Token);
        await Until(async () => (await replica.AppliedAsync()).Length == 4);
        Assert.Equal(0, silent.Requests);
        await again.CancelAsync(); await restarted;
    }

    /// <summary>A page of a paged snapshot, shaped as People's: its position, page, size, total and the names on it.</summary>
    private static object Page(long position, int page, int total, params string[] names) => new { position, page, size = 2, total, names };

    [Fact]
    public async Task A_consumer_bootstraps_from_every_page_of_a_paged_snapshot_in_one_go_from_the_earliest_position()
    {
        var (broker, organisation, replica) = await PublisherAndConsumerAsync();
        await using var _ = broker;
        await PublishAsync(broker, "Ada", "Ben", "Cy", "Dee");
        await using var client = broker.As("organisation");
        // Pages are taken at different moments: People changed between them, so later pages report later positions.
        await using var responder = new SnapshotResponder(broker, "calendars", page => page switch
        {
            1 => Page(2, 1, 5, "Ada", "Ben"),
            2 => Page(3, 2, 5, "Cy", "Dee"),
            3 => Page(4, 3, 5, "Eve"),
            _ => null,
        });
        await responder.Ready;
        using var stop = new CancellationTokenSource();
        var running = new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync) { Bootstrap = ApplySnapshotAsync, RetryDelay = TimeSpan.FromMilliseconds(100) }
            .RunAsync(client.CreateJetStreamContext(), stop.Token);

        await Until(async () => (await replica.AppliedAsync()).Length == 7 && await broker.PendingAcknowledgementsAsync("calendars", "organisation") == 0);
        // Events after the earliest page's position are replayed; applying them by version is the consumer's job.
        Assert.Equal(["snapshot:Ada", "snapshot:Ben", "snapshot:Cy", "snapshot:Dee", "snapshot:Eve", "Cy", "Dee"], await replica.AppliedAsync());
        Assert.Equal([1, 2, 3], responder.Pages);
        await stop.CancelAsync(); await running;
    }

    [Fact]
    public async Task A_page_that_is_not_available_yet_restarts_the_bootstrap_without_applying_any_page()
    {
        var (broker, organisation, replica) = await PublisherAndConsumerAsync();
        await using var _ = broker;
        await using var client = broker.As("organisation");
        var secondPageReady = false;
        await using var responder = new SnapshotResponder(broker, "calendars", page => page switch
        {
            1 => Page(0, 1, 3, "Ada", "Ben"),
            2 when secondPageReady => Page(0, 2, 3, "Cy"),
            _ => null,
        });
        await responder.Ready;
        using var stop = new CancellationTokenSource();
        var running = new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync) { Bootstrap = ApplySnapshotAsync, RetryDelay = TimeSpan.FromMilliseconds(100) }
            .RunAsync(client.CreateJetStreamContext(), stop.Token);

        await Until(() => Task.FromResult(responder.Pages.Count(page => page == 2) >= 2));
        Assert.Empty(await replica.AppliedAsync());
        secondPageReady = true;
        await Until(async () => (await replica.AppliedAsync()).Length == 3);
        Assert.Equal(["snapshot:Ada", "snapshot:Ben", "snapshot:Cy"], await replica.AppliedAsync());
        await stop.CancelAsync(); await running;
    }

    [Fact]
    public async Task A_consumer_keeps_asking_while_no_runtime_answers_and_a_snapshot_that_fails_to_apply_records_nothing()
    {
        var (broker, organisation, replica) = await PublisherAndConsumerAsync();
        await using var _ = broker;
        await using var client = broker.As("organisation");
        var failures = 1;
        var consumer = new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync)
        {
            Bootstrap = async (connection, transaction, pages, ct) =>
            {
                await ApplySnapshotAsync(connection, transaction, pages, ct);
                if (failures-- > 0) throw new InvalidOperationException("Replica unavailable");
            },
            RetryDelay = TimeSpan.FromMilliseconds(100),
        };
        using var stop = new CancellationTokenSource();
        var running = consumer.RunAsync(client.CreateJetStreamContext(), stop.Token);
        await Task.Delay(500);
        Assert.Empty(await replica.AppliedAsync());

        await using var responder = new SnapshotResponder(broker, "calendars", new { position = 0, names = new[] { "Workshop" } });
        await responder.Ready;
        await Until(async () => (await replica.AppliedAsync()).Length == 1);
        Assert.Equal(["snapshot:Workshop"], await replica.AppliedAsync());
        Assert.Equal(2, responder.Requests);
        await stop.CancelAsync(); await running;
    }

    [Fact]
    public async Task A_widget_cannot_publish_under_another_widgets_id()
    {
        await using var broker = await NatsBroker.StartAsync(new BrokerUser("calendars"), new BrokerUser("organisation"));
        await broker.CreateStreamAsync("organisation");
        await using var client = broker.As("calendars");
        await Assert.ThrowsAnyAsync<Exception>(async () =>
            (await client.CreateJetStreamContext().PublishAsync("organisation.orgUnit.created", "forged"u8.ToArray())).EnsureSuccess());
        var stream = await broker.Admin().CreateJetStreamContext().GetStreamAsync("organisation");
        Assert.Equal(0L, (long)stream.Info.State.Messages);
    }

    [Fact]
    public async Task A_widget_cannot_read_another_widgets_consumer()
    {
        var broker = await NatsBroker.StartAsync(new BrokerUser("calendars"), new BrokerUser("organisation", "calendars"), new BrokerUser("leave", "calendars"));
        await using var _ = broker;
        await broker.CreateStreamAsync("calendars");
        await broker.CreateConsumerAsync("calendars", "organisation", ["calendar.*"]);
        await broker.CreateConsumerAsync("calendars", "leave", ["calendar.*"]);
        await PublishAsync(broker, "Workshop");

        await using var leave = broker.As("leave");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            var consumer = await leave.CreateJetStreamContext().GetConsumerAsync("calendars", "organisation", timeout.Token);
            await foreach (var message in consumer.FetchAsync<byte[]>(new NatsJSFetchOpts { MaxMsgs = 1, Expires = TimeSpan.FromSeconds(2) }, cancellationToken: timeout.Token)) await message.AckAsync();
        });
        Assert.Equal(1UL, await broker.PendingAcknowledgementsAsync("calendars", "organisation"));
    }

    [Fact]
    public async Task An_event_that_is_not_a_cloud_event_is_set_aside_instead_of_blocking_later_events()
    {
        var (broker, organisation, replica) = await PublisherAndConsumerAsync();
        await using var _ = broker;
        await using (var admin = broker.Admin())
            (await admin.CreateJetStreamContext().PublishAsync("calendars.calendar.created", "not a cloud event"u8.ToArray())).EnsureSuccess();
        await PublishAsync(broker, "Workshop");
        await using var client = broker.As("organisation");
        using var stop = new CancellationTokenSource();
        var running = new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync).RunAsync(client.CreateJetStreamContext(), stop.Token);

        await Until(async () => await broker.PendingAcknowledgementsAsync("calendars", "organisation") == 0);
        Assert.Equal(["Workshop"], await replica.AppliedAsync());
        await stop.CancelAsync(); await running;
    }

    [Fact]
    public async Task The_delivery_service_relays_and_consumes_while_connected_and_reports_disconnected_when_the_broker_stops()
    {
        var (broker, organisation, replica) = await PublisherAndConsumerAsync();
        await using var _ = broker;
        await broker.CreateStreamAsync("organisation");
        await AppendAsync(organisation, "Brisbane");
        await PublishAsync(broker, "Workshop");
        var status = new EventStatus();
        var service = new EventDeliveryService(broker.Settings("organisation"), "organisation", organisation,
            [new EventConsumer("calendars", "organisation", organisation, replica.ApplyAsync)], status) { PollInterval = TimeSpan.FromMilliseconds(100) };

        await service.StartAsync(CancellationToken.None);
        try
        {
            await Until(async () => (await replica.AppliedAsync()).Length == 1 && await PendingCountAsync(organisation) == 0);
            Assert.Equal("connected", status.State);
            Assert.Single(await broker.MessagesAsync("organisation"));

            await broker.StopAsync();
            await Until(() => Task.FromResult(status.State == "disconnected"));
            await AppendAsync(organisation, "Paris");
            Assert.Equal(1, await PendingCountAsync(organisation));
        }
        finally { await service.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task Without_a_configured_broker_events_are_disconnected_and_nothing_connects()
    {
        Assert.Null(EventSettings.From(Configuration([])));
        Assert.Null(EventSettings.From(Configuration(new() { ["Events:Url"] = "" })));
        Assert.Equal(new EventSettings("nats://broker:4222", "calendars", "secret"),
            EventSettings.From(Configuration(new() { ["Events:Url"] = "nats://broker:4222", ["Events:User"] = "calendars", ["Events:Password"] = "secret" })));

        var status = new EventStatus();
        var calendars = Database("calendars");
        await AppendAsync(calendars, "Workshop");
        var service = new EventDeliveryService(null, "calendars", calendars, [], status);
        await service.StartAsync(CancellationToken.None);
        await service.ExecuteTask!;
        Assert.Equal("disconnected", status.State);
        Assert.Equal(1, await PendingCountAsync(calendars));
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(folder, true); } catch (IOException) { }
    }
}
