using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using NATS.Net;

namespace MyShell.Runtime.Infrastructure;

/// <summary>
/// The runtime's NATS JetStream broker in Podman: one digest-pinned container per runtime prefix, on a runtime-owned
/// network where widgets reach it as <c>broker</c>, with retained events on a named volume. The runtime reaches it on a
/// random loopback port as the admin user. Users live in the server configuration, rewritten and reloaded on each
/// apply; streams and durable consumers are managed through JetStream. The container keeps running when the runtime stops.
/// </summary>
public sealed class PodmanEventBroker(PodmanOptions podman, string resourcePrefix, string adminPassword) : IEventBroker
{
    public const string Image = "docker.io/library/nats:2.12.0-alpine@sha256:5ef5cab0ec8057c0b2017e0579f1de7ff01c9ef6d506b07cfef1e63037854776";
    /// <summary>Marks the broker container as this runtime prefix's; a container with the name but not the label is never touched.</summary>
    public const string OwnershipLabel = "io.myshell.broker";
    private const string AdminUser = "admin";
    private const string ConfigPath = "/etc/nats/myshell.conf";
    private static readonly TimeSpan ConnectDeadline = TimeSpan.FromSeconds(30);
    /// <summary>How often snapshot serving looks for a broker to serve on, and checks that its connection is still open.</summary>
    internal static TimeSpan ServeCheckInterval { get; set; } = TimeSpan.FromSeconds(1);
    private readonly PodmanCli _cli = new(podman);
    private string Container => resourcePrefix + "-broker";
    private string Volume => resourcePrefix + "-broker";
    public string Network => resourcePrefix + "-events";

    public async Task Apply(BrokerPlan plan, CancellationToken token)
    {
        try { await ApplyPlan(plan, token); }
        // The port reports failed external operations as InvalidOperationException, whatever the client library throws.
        catch (Exception error) when (error is NatsException or NatsJSException)
        {
            throw new InvalidOperationException("Event broker: " + error.Message, error);
        }
    }

    private async Task ApplyPlan(BrokerPlan plan, CancellationToken token)
    {
        var existing = await Inspect(token);
        if (existing is null && plan.IsEmpty) return;
        if (existing is not null && existing["Config"]?["Labels"]?[OwnershipLabel]?.GetValue<string>() != resourcePrefix)
            throw new InvalidOperationException($"Container {Container} is not this runtime's broker; it was left untouched.");
        await Ensure(token, ["network", "exists", Network], ["network", "create", Network]);
        await Ensure(token, ["volume", "exists", Volume], ["volume", "create", Volume]);
        if (existing is null)
            await _cli.Run(token, "create", "--name", Container, "--network", Network, "--network-alias", "broker",
                "--publish", "127.0.0.1::4222", "--volume", Volume + ":/data:U", "--label", OwnershipLabel + "=" + resourcePrefix,
                Image, "-c", ConfigPath);
        await WriteConfiguration(plan, token);
        var running = existing?["State"]?["Running"]?.GetValue<bool>() ?? false;
        // A running broker reloads its users; a created or stopped one reads them as it starts.
        if (running) await _cli.Run(token, "kill", "--signal", "HUP", Container);
        else await _cli.Run(token, "start", Container);
        await using var admin = await ConnectAdmin(token);
        await Provision(admin.CreateJetStreamContext(), plan, token);
    }

    public Task ServeSnapshots(Func<string, int, CancellationToken, Task<byte[]?>> read, CancellationToken token) =>
        WhileRunning((admin, lost) => AnswerSnapshots(admin, read, lost, token), token);

    public Task WatchEvents(Action<ObservedEvent> observe, CancellationToken token) =>
        WhileRunning((admin, lost) => Watch(admin, observe, lost, token), token);

    /// <summary>Runs <paramref name="work"/> against the broker whenever it runs, connecting afresh after each loss, until cancelled.</summary>
    private async Task WhileRunning(Func<NatsClient, CancellationToken, Task> work, CancellationToken token)
    {
        try
        {
            while (true)
            {
                try
                {
                    if (await IsRunning(token)) await WhileConnected(work, token);
                }
                // Not running yet, gone, or unreachable: look again shortly; consumers keep asking meanwhile.
                catch (Exception error) when (error is NatsException or InvalidOperationException) { }
                await Task.Delay(ServeCheckInterval, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private async Task<bool> IsRunning(CancellationToken token) =>
        await Inspect(token) is { } existing
        && existing["Config"]?["Labels"]?[OwnershipLabel]?.GetValue<string>() == resourcePrefix
        && (existing["State"]?["Running"]?.GetValue<bool>() ?? false);

    /// <summary>
    /// Works until the connection has been lost for a whole check interval: a restarted broker may publish a new
    /// loopback port, so the work connects afresh rather than retrying the old address.
    /// </summary>
    private async Task WhileConnected(Func<NatsClient, CancellationToken, Task> work, CancellationToken token)
    {
        await using var admin = await ConnectAdmin(token);
        using var lost = CancellationTokenSource.CreateLinkedTokenSource(token);
        var watching = WatchConnection(admin.Connection, lost);
        try { await work(admin, lost.Token); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        finally
        {
            await lost.CancelAsync();
            await watching;
        }
    }

    private static async Task AnswerSnapshots(NatsClient admin, Func<string, int, CancellationToken, Task<byte[]?>> read, CancellationToken lost, CancellationToken token)
    {
        var prefix = EventNaming.SnapshotSubject("");
        await using var subscription = await admin.Connection.SubscribeCoreAsync<byte[]>(EventNaming.SnapshotSubject("*"), cancellationToken: token);
        await foreach (var request in subscription.Msgs.ReadAllAsync(lost))
        {
            if (request.ReplyTo is null) continue;
            byte[]? body;
            try { body = await read(request.Subject[prefix.Length..], EventNaming.SnapshotPage(request.Data ?? []), token); }
            catch (Exception error) when (error is not OperationCanceledException) { body = null; }
            await request.ReplyAsync(body ?? [], headers: body is null ? new NatsHeaders { [EventNaming.SnapshotStatusHeader] = EventNaming.SnapshotWaiting } : null,
                cancellationToken: token);
        }
    }

    /// <summary>
    /// Sees every message on widget subjects. Runtime subjects (<c>_…</c>) and JetStream's own (<c>$…</c>) are skipped, and so
    /// is anything that is not a CloudEvent or whose source is not the widget that owns the subject. Data is never read.
    /// </summary>
    private static async Task Watch(NatsClient admin, Action<ObservedEvent> observe, CancellationToken lost, CancellationToken token)
    {
        await using var subscription = await admin.Connection.SubscribeCoreAsync<byte[]>(">", cancellationToken: token);
        await foreach (var message in subscription.Msgs.ReadAllAsync(lost))
        {
            if (message.Subject.StartsWith('_') || message.Subject.StartsWith('$') || message.Data is not { } data) continue;
            if (Envelope(data) is { } observed && message.Subject.StartsWith(observed.Source + ".", StringComparison.Ordinal)) observe(observed);
        }
    }

    private static ObservedEvent? Envelope(byte[] data)
    {
        try
        {
            using var document = JsonDocument.Parse(data);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("specversion", out var version) || version.GetString() != "1.0") return null;
            return new(DateTimeOffset.Parse(root.GetProperty("time").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                root.GetProperty("source").GetString()!, root.GetProperty("type").GetString()!, root.GetProperty("sequence").GetInt64(),
                Guid.Parse(root.GetProperty("id").GetString()!));
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentNullException)
        {
            return null;
        }
    }

    private static async Task WatchConnection(INatsConnection connection, CancellationTokenSource lost)
    {
        var closedChecks = 0;
        try
        {
            while (closedChecks < 2)
            {
                await Task.Delay(ServeCheckInterval, lost.Token);
                closedChecks = connection.ConnectionState == NatsConnectionState.Open ? 0 : closedChecks + 1;
            }
            await lost.CancelAsync();
        }
        catch (OperationCanceledException) { }
    }

    private async Task<JsonNode?> Inspect(CancellationToken token)
    {
        var exists = await _cli.Execute(token, "container", "exists", Container);
        if (exists.Code == 1) return null;
        if (exists.Code != 0) throw new InvalidOperationException("Podman container exists: " + exists.Error);
        return JsonNode.Parse(await _cli.Run(token, "container", "inspect", Container))!.AsArray().Single();
    }

    private async Task Ensure(CancellationToken token, string[] exists, string[] create)
    {
        var found = await _cli.Execute(token, exists);
        if (found.Code == 0) return;
        if (found.Code != 1) throw new InvalidOperationException("Podman " + string.Join(' ', exists[..2]) + ": " + found.Error);
        await _cli.Run(token, create);
    }

    private async Task WriteConfiguration(BrokerPlan plan, CancellationToken token)
    {
        var file = Path.Combine(Path.GetTempPath(), "myshell-broker-" + Guid.NewGuid().ToString("N") + ".conf");
        try
        {
            await File.WriteAllTextAsync(file, Configuration(plan), token);
            await _cli.Run(token, "cp", file, Container + ":" + ConfigPath);
        }
        finally { File.Delete(file); }
    }

    /// <summary>The server configuration: JetStream on the volume, the admin user and one restricted user per widget.</summary>
    internal string Configuration(BrokerPlan plan)
    {
        static string List(IEnumerable<string> subjects) => "[" + string.Join(", ", subjects.Select(subject => "\"" + subject + "\"")) + "]";
        // An empty allow list would allow everything, so a user with nothing to publish is denied everything instead.
        static string Rule(IReadOnlyList<string> allowed) => allowed.Count == 0 ? "{ deny: [\">\"] }" : "{ allow: " + List(allowed) + " }";
        var text = new StringBuilder();
        text.AppendLine("listen: \"0.0.0.0:4222\"");
        text.AppendLine("jetstream { store_dir: \"/data\" }");
        text.AppendLine("accounts { WIDGETS { jetstream: enabled, users: [");
        text.AppendLine($"  {{ user: \"{AdminUser}\", password: \"{adminPassword}\" }}");
        foreach (var user in plan.Users)
            text.AppendLine($"  {{ user: \"{user.Name}\", password: \"{user.Password}\", permissions: {{ publish: {Rule(user.Publish)}, subscribe: {Rule(user.Subscribe)} }} }}");
        text.AppendLine("] } }");
        return text.ToString();
    }

    private async Task<NatsClient> ConnectAdmin(CancellationToken token)
    {
        var address = (await _cli.Run(token, "port", Container, "4222/tcp")).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()
            ?? throw new InvalidOperationException($"Podman port: {Container} has no published broker port.");
        var deadline = DateTime.UtcNow + ConnectDeadline;
        while (true)
        {
            var client = new NatsClient(new NatsOpts
            {
                Url = "nats://" + address, Name = "myshell-runtime", AuthOpts = new NatsAuthOpts { Username = AdminUser, Password = adminPassword },
                ConnectTimeout = TimeSpan.FromSeconds(2), RequestTimeout = TimeSpan.FromSeconds(5),
            });
            try
            {
                await client.ConnectAsync();
                return client;
            }
            catch (NatsException) when (DateTime.UtcNow < deadline)
            {
                await client.DisposeAsync();
                await Task.Delay(200, token);
            }
            catch
            {
                await client.DisposeAsync();
                throw;
            }
        }
    }

    /// <summary>Creates missing streams, creates or updates planned consumers whose stream exists, deletes every other consumer.</summary>
    private static async Task Provision(INatsJSContext js, BrokerPlan plan, CancellationToken token)
    {
        var streams = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var name in js.ListStreamNamesAsync(cancellationToken: token)) streams.Add(name);
        foreach (var stream in plan.Streams.Where(stream => !streams.Contains(stream.Name)))
        {
            await js.CreateStreamAsync(new StreamConfig(stream.Name, [.. stream.Subjects])
            {
                Storage = StreamConfigStorage.File,
                // Lets JetStream drop a resend of an event acknowledged before its outbox row was marked sent.
                DuplicateWindow = TimeSpan.FromMinutes(2),
            }, token);
            streams.Add(stream.Name);
        }
        foreach (var stream in streams)
        {
            var planned = plan.Consumers.Where(consumer => consumer.Stream == stream).ToDictionary(consumer => consumer.Name, StringComparer.Ordinal);
            var present = new List<string>();
            await foreach (var name in js.ListConsumerNamesAsync(stream, token)) present.Add(name);
            foreach (var stale in present.Where(name => !planned.ContainsKey(name)))
                await js.DeleteConsumerAsync(stream, stale, token);
            foreach (var consumer in planned.Values)
                await js.CreateOrUpdateConsumerAsync(stream, new ConsumerConfig(consumer.Name)
                {
                    AckPolicy = ConsumerConfigAckPolicy.Explicit,
                    DeliverPolicy = ConsumerConfigDeliverPolicy.All,
                    FilterSubjects = [.. consumer.FilterSubjects],
                }, token);
        }
    }
}
