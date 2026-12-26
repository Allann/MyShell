using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyShell.EventDelivery;
using MyShell.WidgetContracts;
using NATS.Client.Core;
using NATS.Net;
using Xunit;

namespace Widget.Events.Tests;

/// <summary>
/// Leave slice 2b, S2-13 and S2-15: a consumer that follows resets notices that its source was reset or reinstalled, against a
/// real broker whose stream still holds the earlier installation's events.
/// </summary>
public sealed class PublisherResetTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("myshell-reset-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private Func<SqliteConnection> Database(string name) => () => new SqliteConnection($"Data Source={Path.Combine(folder, name + ".db")};Pooling=False");

    private static async Task<Guid> OriginAsync(Func<SqliteConnection> open)
    {
        await using var connection = open(); await connection.OpenAsync();
        await SqliteOutbox.EnsureAsync(connection, null);
        return await SqliteOutbox.OriginAsync(connection, null);
    }

    /// <summary>Publishes one event per name from an installation's own database.</summary>
    private static async Task PublishAsync(NatsBroker broker, Func<SqliteConnection> installation, params string[] names)
    {
        await using (var connection = installation())
        {
            await connection.OpenAsync();
            await SqliteOutbox.EnsureAsync(connection, null);
            foreach (var name in names)
            {
                await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync();
                await SqliteOutbox.AppendAsync(connection, transaction, "calendar.created", JsonSerializer.Serialize(new { name }), DateTimeOffset.UtcNow);
                await transaction.CommitAsync();
            }
        }
        await using var client = broker.As("calendars");
        await new OutboxRelay("calendars", installation).PublishPendingAsync(client.CreateJetStreamContext(), CancellationToken.None);
    }

    /// <summary>The consumer's copy: a snapshot replaces it, an event adds to it.</summary>
    private sealed class Copy(Func<SqliteConnection> open)
    {
        private static async Task RunAsync(SqliteConnection connection, SqliteTransaction? transaction, string sql, string? name = null)
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            if (name is not null) command.Parameters.AddWithValue("$name", name);
            await command.ExecuteNonQueryAsync();
        }

        public async Task CreateAsync()
        {
            await using var connection = open(); await connection.OpenAsync();
            await RunAsync(connection, null, "CREATE TABLE copy (name TEXT NOT NULL)");
        }

        private static Task ApplyAsync(SqliteConnection connection, SqliteTransaction transaction, CloudEvent received, CancellationToken ct) =>
            RunAsync(connection, transaction, "INSERT INTO copy(name) VALUES ($name)", received.Data.GetProperty("name").GetString());

        private static async Task ReplaceAsync(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<JsonElement> pages, CancellationToken ct)
        {
            await RunAsync(connection, transaction, "DELETE FROM copy");
            foreach (var name in pages.SelectMany(p => p.GetProperty("names").EnumerateArray())) await RunAsync(connection, transaction, "INSERT INTO copy(name) VALUES ($name)", name.GetString());
        }

        public EventConsumer Consumer() => new("calendars", "organisation", open, ApplyAsync) { Bootstrap = ReplaceAsync, FollowsResets = true, RetryDelay = TimeSpan.FromMilliseconds(100) };

        public async Task<string[]> NamesAsync()
        {
            await using var connection = open(); await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM copy ORDER BY rowid";
            await using var reader = await command.ExecuteReaderAsync();
            var names = new List<string>();
            while (await reader.ReadAsync()) names.Add(reader.GetString(0));
            return [.. names];
        }
    }

    private sealed class Scene(NatsBroker broker, Copy copy, Func<SqliteConnection> consumer) : IAsyncDisposable
    {
        private readonly CancellationTokenSource stop = new();
        private readonly List<Task> running = [];
        private readonly NatsClient admin = broker.Admin(), organisation = broker.As("organisation");
        private readonly TaskCompletionSource ready = new();
        public NatsBroker Broker => broker;
        public Copy Copy => copy;
        public Func<SqliteConnection> ConsumerDatabase => consumer;
        public object? Snapshot { get; set; }

        /// <summary>Answers snapshot requests with <see cref="Snapshot"/> as the runtime does, or "waiting" without one.</summary>
        public Task RelaySnapshotsAsync()
        {
            running.Add(Task.Run(async () =>
            {
                await using var subscription = await admin.Connection.SubscribeCoreAsync<byte[]>(EventNaming.SnapshotSubject("calendars"), cancellationToken: stop.Token);
                ready.SetResult();
                await foreach (var request in subscription.Msgs.ReadAllAsync(stop.Token))
                    await (Snapshot is { } body
                        ? request.ReplyAsync(JsonSerializer.SerializeToUtf8Bytes(body))
                        : request.ReplyAsync(Array.Empty<byte>(), headers: new NatsHeaders { [EventNaming.SnapshotStatusHeader] = EventNaming.SnapshotWaiting }));
            }));
            return ready.Task;
        }

        public void Consume() => running.Add(copy.Consumer().RunAsync(organisation.CreateJetStreamContext(), stop.Token));

        public async Task HoldsAsync(params string[] names)
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (!(await copy.NamesAsync()).SequenceEqual(names) || await broker.PendingAcknowledgementsAsync("calendars", "organisation") != 0)
            {
                Assert.True(DateTime.UtcNow < deadline, "The copy holds: " + string.Join(", ", await copy.NamesAsync()));
                await Task.Delay(100);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await stop.CancelAsync();
            foreach (var task in running) try { await task; } catch (OperationCanceledException) { }
            await admin.DisposeAsync(); await organisation.DisposeAsync(); await broker.DisposeAsync();
            stop.Dispose();
        }
    }

    private async Task<Scene> SceneAsync()
    {
        var broker = await NatsBroker.StartAsync(new BrokerUser("calendars"), new BrokerUser("organisation", "calendars"));
        await broker.CreateStreamAsync("calendars");
        await broker.CreateConsumerAsync("calendars", "organisation", ["calendar.*"], null);
        var consumer = Database("organisation");
        var copy = new Copy(consumer);
        await copy.CreateAsync();
        var scene = new Scene(broker, copy, consumer);
        await scene.RelaySnapshotsAsync();
        return scene;
    }

    [Fact]
    public async Task Every_event_carries_its_publishers_origin_which_a_reinstall_changes()
    {
        await using var scene = await SceneAsync();
        var (first, second) = (Database("first"), Database("second"));

        await PublishAsync(scene.Broker, first, "Workshop", "Office");
        await PublishAsync(scene.Broker, second, "Workshop");

        var origins = (await scene.Broker.MessagesAsync("calendars")).Select(m => m.Origin).ToArray();
        Assert.Equal([await OriginAsync(first), await OriginAsync(first), await OriginAsync(second)], origins.Cast<Guid?>().Select(o => o!.Value));
        Assert.NotEqual(origins[0], origins[2]);
    }

    [Fact]
    public async Task A_reset_source_is_copied_again_though_its_positions_start_over()
    {
        await using var scene = await SceneAsync();
        var (first, second) = (Database("first"), Database("second"));
        await PublishAsync(scene.Broker, first, "Workshop", "Office", "Depot");
        scene.Snapshot = new { origin = await OriginAsync(first), position = 3, names = new[] { "Workshop", "Office", "Depot" } };
        scene.Consume();
        await scene.HoldsAsync("Workshop", "Office", "Depot");

        // Positions 1 and 2 again: below the position the consumer had reached.
        scene.Snapshot = new { origin = await OriginAsync(second), position = 1, names = new[] { "Annex" } };
        await PublishAsync(scene.Broker, second, "Annex", "Lab");

        await scene.HoldsAsync("Annex", "Lab");
    }

    [Fact]
    public async Task A_new_consumer_ignores_what_an_earlier_installation_published()
    {
        await using var scene = await SceneAsync();
        var (first, second) = (Database("first"), Database("second"));
        await PublishAsync(scene.Broker, first, "Workshop", "Office");
        await PublishAsync(scene.Broker, second, "Annex");
        scene.Snapshot = new { origin = await OriginAsync(second), position = 1, names = new[] { "Annex" } };

        scene.Consume();
        await scene.HoldsAsync("Annex");
        await PublishAsync(scene.Broker, second, "Lab");

        await scene.HoldsAsync("Annex", "Lab");
    }

    [Fact]
    public async Task A_consumer_from_before_origins_copies_its_source_once_more()
    {
        await using var scene = await SceneAsync();
        var source = Database("first");
        await using (var connection = scene.ConsumerDatabase())
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE event_sources (source TEXT PRIMARY KEY, position INTEGER NOT NULL);
                INSERT INTO event_sources VALUES ('calendars', 0);
                INSERT INTO copy VALUES ('Gone');
                """;
            await command.ExecuteNonQueryAsync();
        }
        scene.Snapshot = new { origin = await OriginAsync(source), position = 0, names = new[] { "Workshop" } };

        scene.Consume();

        await scene.HoldsAsync("Workshop");
    }

    [Fact]
    public async Task An_event_from_a_new_installation_waits_until_its_snapshot_is_available()
    {
        await using var scene = await SceneAsync();
        var (first, second) = (Database("first"), Database("second"));
        scene.Snapshot = new { origin = await OriginAsync(first), position = 0, names = new[] { "Workshop" } };
        scene.Consume();
        await scene.HoldsAsync("Workshop");

        scene.Snapshot = null;
        await PublishAsync(scene.Broker, second, "Annex");
        await Task.Delay(500);
        Assert.Equal(["Workshop"], await scene.Copy.NamesAsync());
        scene.Snapshot = new { origin = await OriginAsync(second), position = 1, names = new[] { "Annex" } };

        await scene.HoldsAsync("Annex");
    }
}
