using Xunit;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using MyShell.EventDelivery;
using MyShell.WidgetContracts;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using NATS.Net;

namespace Widget.Events.Tests;

/// <summary>A widget's broker identity in a test: what it may publish, and the sources whose consumers it may read.</summary>
public sealed record BrokerUser(string Widget, params string[] Consumes);

/// <summary>
/// A real, pinned NATS JetStream server in Podman, one per test, with a user per widget restricted as the runtime will
/// restrict it: publish only under its own id, read only its own durable consumers and ask for their sources' snapshots,
/// replies only on its own inbox prefix.
/// </summary>
public sealed class NatsBroker : IAsyncDisposable
{
    public const string Image = "docker.io/library/nats:2.12.0-alpine@sha256:5ef5cab0ec8057c0b2017e0579f1de7ff01c9ef6d506b07cfef1e63037854776";
    private const string Connection = "myshell-spike";
    private readonly string name = "myshell-events-test-" + Guid.NewGuid().ToString("N")[..12];
    private readonly Dictionary<string, string> passwords = [];
    private const string AdminUser = "admin";
    public string Url { get; private set; } = "";

    public static async Task<NatsBroker> StartAsync(params BrokerUser[] users)
    {
        var broker = new NatsBroker();
        try { await broker.CreateAsync(users); }
        catch { await broker.DisposeAsync(); throw; }
        return broker;
    }

    private async Task CreateAsync(BrokerUser[] users)
    {
        passwords[AdminUser] = Secret();
        foreach (var user in users) passwords[user.Widget] = Secret();
        var config = Path.Combine(Path.GetTempPath(), name + ".conf");
        await File.WriteAllTextAsync(config, Configuration(users));
        try
        {
            await Require("create", "--name", name, "--publish", "127.0.0.1::4222", Image, "-c", "/etc/nats/myshell.conf");
            await Require("cp", config, name + ":/etc/nats/myshell.conf");
        }
        finally { File.Delete(config); }
        await StartAgainAsync();
    }

    /// <summary>Starts the stopped broker; its retained streams survive, as the runtime's named volume will keep them.</summary>
    public async Task StartAgainAsync()
    {
        await Require("start", name);
        Url = "nats://" + (await Require("port", name, "4222/tcp")).Trim().Split('\n')[0].Trim();
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            await using var admin = Admin();
            try { await admin.ConnectAsync(); return; }
            catch (NatsException) when (DateTime.UtcNow < deadline) { await Task.Delay(200); }
        }
    }

    public Task StopAsync() => Require("stop", "--time", "1", name);

    public EventSettings Settings(string widget) => new(Url, widget, passwords[widget]);

    public NatsClient As(string widget) => new(Settings(widget).ToOptions());

    public NatsClient Admin() => new(new NatsOpts
    {
        Url = Url, AuthOpts = new NatsAuthOpts { Username = AdminUser, Password = passwords[AdminUser] },
        ConnectTimeout = TimeSpan.FromSeconds(1), RequestTimeout = TimeSpan.FromSeconds(5),
    });

    /// <summary>Creates a widget's stream, as the runtime does at install.</summary>
    public async Task CreateStreamAsync(string widget)
    {
        await using var admin = Admin();
        await admin.CreateJetStreamContext().CreateStreamAsync(new StreamConfig(widget, [widget + ".>"]) { DuplicateWindow = TimeSpan.FromMinutes(2) });
    }

    /// <summary>Creates a consumer's durable consumer on a source's stream, as the runtime does at install.</summary>
    public async Task CreateConsumerAsync(string source, string consumer, string[] types, TimeSpan? ackWait = null)
    {
        await using var admin = Admin();
        await admin.CreateJetStreamContext().CreateOrUpdateConsumerAsync(source, new ConsumerConfig(consumer)
        {
            AckPolicy = ConsumerConfigAckPolicy.Explicit,
            AckWait = ackWait ?? TimeSpan.FromSeconds(30),
            FilterSubjects = types.Select(type => source + "." + type).ToArray(),
        });
    }

    /// <summary>Every message in a stream, in stream order, read as the administrator.</summary>
    public async Task<IReadOnlyList<CloudEvent>> MessagesAsync(string stream)
    {
        await using var admin = Admin();
        var js = admin.CreateJetStreamContext();
        var info = await js.GetStreamAsync(stream);
        var messages = new List<CloudEvent>();
        for (var sequence = info.Info.State.FirstSeq; sequence <= info.Info.State.LastSeq && info.Info.State.Messages > 0; sequence++)
        {
            var message = await info.GetAsync(new StreamMsgGetRequest { Seq = sequence });
            messages.Add(CloudEvent.Parse(message.Message.Data.Span));
        }
        return messages;
    }

    public async Task<ulong> PendingAcknowledgementsAsync(string stream, string consumer)
    {
        await using var admin = Admin();
        var info = await admin.CreateJetStreamContext().GetConsumerAsync(stream, consumer);
        return (ulong)info.Info.NumAckPending + info.Info.NumPending;
    }

    private string Configuration(BrokerUser[] users)
    {
        static string List(IEnumerable<string> subjects) => "[" + string.Join(", ", subjects.Select(s => "\"" + s + "\"")) + "]";
        var lines = new StringBuilder();
        lines.AppendLine("listen: \"0.0.0.0:4222\"");
        lines.AppendLine("jetstream { store_dir: \"/data\" }");
        lines.AppendLine("accounts { WIDGETS { jetstream: enabled, users: [");
        lines.AppendLine($"  {{ user: \"{AdminUser}\", password: \"{passwords[AdminUser]}\" }}");
        foreach (var user in users)
        {
            var publish = new List<string> { user.Widget + ".>" };
            foreach (var source in user.Consumes)
                publish.AddRange([EventNaming.SnapshotSubject(source), $"$JS.API.CONSUMER.INFO.{source}.{user.Widget}", $"$JS.API.CONSUMER.MSG.NEXT.{source}.{user.Widget}", $"$JS.ACK.{source}.{user.Widget}.>"]);
            lines.AppendLine($"  {{ user: \"{user.Widget}\", password: \"{passwords[user.Widget]}\", permissions: {{ publish: {{ allow: {List(publish)} }}, subscribe: {{ allow: {List([EventSettings.InboxPrefixFor(user.Widget) + ".>"])} }} }} }}");
        }
        lines.AppendLine("] } }");
        return lines.ToString();
    }

    private static string Secret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    private static string Executable()
    {
        if (Environment.GetEnvironmentVariable("PODMAN_EXE") is { Length: > 0 } configured) return configured;
        var candidates = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(folder => Path.Combine(folder, "podman.exe"))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs/Podman/podman.exe"))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "RedHat/Podman/podman.exe"));
        return candidates.FirstOrDefault(File.Exists) ?? throw new InvalidOperationException("podman.exe was not found");
    }

    private static async Task<string> Require(params string[] args)
    {
        var info = new ProcessStartInfo(Executable()) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "--connection", Connection }.Concat(args)) info.ArgumentList.Add(arg);
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new InvalidOperationException($"podman {args[0]} failed: {await error}");
        return await output;
    }

    public async ValueTask DisposeAsync()
    {
        try { await Require("rm", "--force", "--ignore", name); } catch (InvalidOperationException) { }
    }
}
