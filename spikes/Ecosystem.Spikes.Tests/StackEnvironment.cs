using System.Net.Http.Json;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using NATS.Net;
using Podman.Runtime;
using Xunit;

namespace Ecosystem.Spikes.Tests;

public sealed class StackEnvironment : IAsyncLifetime
{
    public string Prefix { get; } = "myshell-gates-" + Guid.NewGuid().ToString("N");
    public string Image => "localhost/" + Prefix + ":event";
    public string Broker => Prefix + "-broker";
    public string BrokerUrl { get; private set; } = "";
    private string? _brokerPort;
    private readonly List<string> _containers = [];
    private readonly List<string> _volumes = [];
    private readonly PodmanCli _cli = new(Environment.GetEnvironmentVariable("PODMAN_EXE") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs/Podman/podman.exe"));
    private readonly string _connection = Environment.GetEnvironmentVariable("PODMAN_CONNECTION") ?? "myshell-spike";
    public static string Root
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(directory.FullName, "global.json"))) directory = directory.Parent!;
            return directory.FullName;
        }
    }

    public async Task InitializeAsync()
    {
        await Run("network", "create", Prefix);
        await Volume("broker");
        await StartBroker();
        await Run("build", "--tag", Image, "--file", Path.Combine(Root, "spikes/Event.Widget/Containerfile"), Root);
    }

    public async Task StartBroker()
    {
        if (!_containers.Contains(Broker)) _containers.Add(Broker);
        await Run("run", "--detach", "--name", Broker, "--network", Prefix, "--network-alias", "broker",
            "--publish", "127.0.0.1:" + (_brokerPort ?? "") + ":4222", "--volume", Prefix + "-broker:/data:U",
            "docker.io/library/nats:2.12.0-alpine@sha256:5ef5cab0ec8057c0b2017e0579f1de7ff01c9ef6d506b07cfef1e63037854776", "-js", "-sd", "/data");
        var address = (await Run("port", Broker, "4222/tcp")).Trim();
        _brokerPort = address.Split(':')[^1];
        BrokerUrl = "nats://" + address;
        await Until(async () =>
        {
            await using var client = Client();
            try { await client.ConnectAsync(); return true; } catch (NatsException) { return false; }
        });
    }

    public NatsClient Client() => new(new NatsOpts { Url = BrokerUrl, ConnectTimeout = TimeSpan.FromSeconds(1), RequestTimeout = TimeSpan.FromSeconds(2) });

    public async Task Register(params string[] names)
    {
        await using var client = Client();
        var js = client.CreateJetStreamContext();
        await js.CreateStreamAsync(new StreamConfig("FACTS", ["facts.>"])
        {
            Retention = StreamConfigRetention.Interest, Storage = StreamConfigStorage.File,
            MaxBytes = 4 * 1024 * 1024, Discard = StreamConfigDiscard.New
        });
        foreach (var name in names)
            await js.CreateOrUpdateConsumerAsync("FACTS", new ConsumerConfig(name)
            { AckPolicy = ConsumerConfigAckPolicy.Explicit, AckWait = TimeSpan.FromSeconds(1),
                FilterSubject = name == "calendar" ? "facts.>" : "facts.location" });
    }

    public async Task<string> Widget(string name, string? consumer = null, bool pauseBeforeAck = false)
    {
        var container = Prefix + "-" + name;
        if (!_volumes.Contains(Prefix + "-" + name)) await Volume(name);
        if (!_containers.Contains(container)) _containers.Add(container);
        await Run("run", "--detach", "--name", container, "--network", Prefix,
            "--publish", "127.0.0.1::8080", "--publish", "127.0.0.1::8081", "--volume", Prefix + "-" + name + ":/data:U",
            "--env", "Broker=nats://broker:4222", "--env", "Consumer=" + (consumer ?? ""),
            "--env", "PauseBeforeAck=" + pauseBeforeAck, Image);
        var address = "http://" + (await Run("port", container, "8080/tcp")).Trim();
        await Until(async () => { try { using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(1) }; return (await http.GetAsync(address + "/health")).IsSuccessStatusCode; } catch (HttpRequestException) { return false; } catch (TaskCanceledException) { return false; } });
        return address;
    }

    public async Task Volume(string name)
    {
        var volume = Prefix + "-" + name;
        _volumes.Add(volume);
        await Run("volume", "create", volume);
    }

    public async Task<string> Run(params string[] args)
    {
        var result = await _cli.RunAsync(["--connection", _connection, .. args]);
        Assert.True(result.ExitCode == 0, $"Podman {args[0]}: {result.Error}");
        return result.Output;
    }

    public static async Task Until(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            if (await condition()) return;
            await Task.Delay(250);
        }
        Assert.Fail("Expected observable state was not reached within 60 checks.");
    }

    public async Task DisposeAsync()
    {
        var containers = (await Run("ps", "--all", "--filter", "name=^" + Prefix + "-", "--format", "{{.Names}}")).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var container in containers)
        {
            Assert.StartsWith(Prefix + "-", container);
            await Run("rm", "--force", container);
        }
        var volumes = (await Run("volume", "ls", "--filter", "name=^" + Prefix + "-", "--format", "{{.Name}}")).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var volume in volumes)
        {
            Assert.StartsWith(Prefix + "-", volume);
            await Run("volume", "rm", volume);
        }
        var images = (await Run("images", "--filter", "reference=localhost/" + Prefix + ":*", "--format", "{{.Repository}}:{{.Tag}}")).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var image in images) await Run("rmi", image);
        await Run("network", "rm", Prefix);
    }
}
