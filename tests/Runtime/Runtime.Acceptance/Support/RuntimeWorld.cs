using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyShell.Runtime;
using MyShell.Runtime.Domain;
using MyShell.Runtime.Infrastructure;
using MyShell.WidgetContracts;
using Xunit;

namespace Runtime.Acceptance.Support;

/// <summary>
/// One runtime installation on disk (approved folder, cache, catalog) plus the simulated containers it manages.
/// The agent can be stopped and started again over the same state, as a restarted runtime would be.
/// </summary>
public sealed class RuntimeWorld : IAsyncDisposable
{
    public const string ShellOrigin = "https://shell.dev.localhost:7443";
    public const string Prefix = "accept";

    private readonly string _root = Directory.CreateTempSubdirectory("myshell-acceptance-").FullName;
    private readonly Dictionary<string, WidgetManifest> _manifests = new(StringComparer.Ordinal);
    private CancellationTokenSource? _running;
    private Task? _loopRun;

    public RuntimeWorld()
    {
        Containers = new SimulatedContainers(Effects);
        Broker = new SimulatedBroker(Effects);
        Probe = new SimulatedProbe(Containers, Effects, image => _manifests.GetValueOrDefault(image));
    }

    public EffectLog Effects { get; } = new();
    public SimulatedContainers Containers { get; }
    public SimulatedBroker Broker { get; }
    public FileBrokerSecrets Secrets => new(Path.Combine(_root, "cache", "broker.secret"));
    public SimulatedProbe Probe { get; }
    public string Approved => Path.Combine(_root, "approved");
    public string CacheRoot => Path.Combine(_root, "cache", "releases");
    public string CatalogPath => Path.Combine(_root, "cache", "runtime.db");
    public SqliteInstallationCatalog Catalog => new(CatalogPath);
    public FolderReleaseCache Cache => new(CacheRoot);
    public AllocationSettings Allocation { get; } = new(new Uri(ShellOrigin), Prefix);
    public Registry Registry { get; private set; } = new();
    public RuntimeAgent? Agent { get; private set; }
    public MyShell.Runtime.Containers? Endpoints { get; private set; }
    public RuntimeLoop? Loop { get; private set; }
    public RuntimeLimits Limits { get; set; } = RuntimeLimits.Default;
    /// <summary>The clock for activation deadlines and readiness polling; a scenario may set it to <see cref="Time"/>.</summary>
    public TimeProvider ActivationTime { get; set; } = TimeProvider.System;
    /// <summary>The loop's clock; it moves only when a scenario advances it.</summary>
    public FakeTimeProvider Time { get; } = new();
    /// <summary>Folder notifications from the real watcher, which a scenario can stop delivering.</summary>
    public GatedReleaseSource Source => _source ??= new GatedReleaseSource(new FolderReleaseSource(Approved));
    private GatedReleaseSource? _source;

    public static WidgetManifest ManifestFor(string id) =>
        new(1, id, "Widget " + id, "1.0.0", [new WidgetView("main", "Widget " + id, "/", [])], []);

    /// <summary>Publishes a complete approved release folder for the widget: archive first, release.json last.</summary>
    public async Task<string> Publish(string id, int containerPort = 8080)
    {
        var folder = await PublishArchive(id);
        await PublishDeclaration(id, change: release => release with { Hosting = release.Hosting with { ContainerPort = containerPort } });
        return folder;
    }

    public string FolderOf(string folderName) => Path.Combine(Approved, folderName);
    public static string ImageOf(string id) => "localhost/" + id + ":1.0.0";

    /// <summary>Copies the widget's image archive into the approved folder (named after the widget unless given); its container will serve <see cref="ManifestFor"/>.</summary>
    public async Task<string> PublishArchive(string id, string? folderName = null)
    {
        var folder = FolderOf(folderName ?? id);
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "image.tar"), SimulatedContainers.ArchiveFor(ImageOf(id)));
        _manifests.TryAdd(ImageOf(id), ManifestFor(id));
        return folder;
    }

    /// <summary>The release declaration a complete publication of the widget carries, optionally changed (for a defect).</summary>
    public static WidgetRelease ReleaseFor(string id) => new(1, ManifestFor(id), new WidgetHosting(8080, "/health", "/widget.json"), ImageOf(id),
        Convert.ToHexString(SHA256.HashData(SimulatedContainers.ArchiveFor(ImageOf(id)))));

    /// <summary>Publishes release.json, which completes the publication.</summary>
    public async Task PublishDeclaration(string id, string? folderName = null, Func<WidgetRelease, WidgetRelease>? change = null)
    {
        var folder = FolderOf(folderName ?? id);
        Directory.CreateDirectory(folder);
        var release = (change ?? (release => release))(ReleaseFor(id));
        await File.WriteAllTextAsync(Path.Combine(folder, "release.json"), JsonSerializer.Serialize(release, WidgetContractJson.Options));
    }

    public const string Capability = "evaluate";

    /// <summary>The widget's manifest declaring one domain capability, served by <see cref="WidgetBackend"/>.</summary>
    public static WidgetManifest WithCapability(string id) => ManifestFor(id) with
    {
        Capabilities = [new WidgetCapability(Capability, "Evaluate", "POST", WidgetBackend.CapabilityPath)],
    };

    /// <summary>Publishes a release declaring <see cref="Capability"/>, whose container publishes the backend's real port.</summary>
    public async Task PublishWithBackend(string id, WidgetBackend backend)
    {
        Containers.HostPorts[ImageOf(id)] = backend.Port;
        Serve(id, WithCapability(id));
        await PublishArchive(id);
        await PublishDeclaration(id, change: release => release with { Manifest = WithCapability(id) });
    }

    /// <summary>Publishes a contract version 2 release declaring these events; its container serves the same manifest, and with a backend its real routes.</summary>
    public async Task PublishWithEvents(string id, WidgetEvents events, WidgetBackend? backend = null)
    {
        if (backend is not null) Containers.HostPorts[ImageOf(id)] = backend.Port;
        var manifest = ManifestFor(id) with { ContractVersion = 2, Events = events };
        Serve(id, manifest);
        await PublishArchive(id);
        await PublishDeclaration(id, change: release => release with { ContractVersion = 2, Manifest = manifest });
    }

    /// <summary>Containers of this widget's image will serve this manifest instead of the one its release declares.</summary>
    public void Serve(string id, WidgetManifest manifest) => _manifests[ImageOf(id)] = manifest;

    /// <summary>Replaces the release cache the next started runtime uses, for example to change a release while it is cached.</summary>
    public Func<IReleaseCache, IReleaseCache> CacheDecorator { get; set; } = cache => cache;

    public async Task Start()
    {
        CreateAgent();
        await Agent!.Start(_running!.Token);
    }

    /// <summary>Starts the runtime as the host does: through its loop, with time from <see cref="Time"/>.</summary>
    public async Task StartLoop()
    {
        CreateAgent();
        Loop = new RuntimeLoop(Agent!, Source, Time, RuntimeLoopOptions.Default);
        var token = _running!.Token;
        _loopRun = Task.Run(() => Loop.Run(token));
        await UntilTicks(1);
    }

    /// <summary>Waits in real time until the loop has completed this many ticks.</summary>
    public async Task UntilTicks(int ticks)
    {
        for (var i = 0; i < 500 && Loop!.Ticks < ticks; i++)
        {
            if (_loopRun!.IsFaulted) await _loopRun;
            await Task.Delay(10);
        }
        Assert.True(Loop!.Ticks >= ticks, $"The loop completed {Loop.Ticks} ticks, expected {ticks}.");
    }

    private void CreateAgent()
    {
        if (Agent is not null) throw new InvalidOperationException("The runtime is already running.");
        Registry = new Registry();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Shell:Origin"] = ShellOrigin, ["Shell:ResourcePrefix"] = Prefix,
        }).Build();
        Endpoints = new MyShell.Runtime.Containers(configuration, Registry, Containers, Probe, new SimulatedIngressSecrets(), ActivationTime);
        Agent = new RuntimeAgent(Source, new RecordingVerifier(new Sha256ReleaseVerifier(), Effects), CacheDecorator(Cache), Catalog,
            Containers, Registry, Endpoints, Allocation, Limits, NullLogger<RuntimeAgent>.Instance,
            new EventProvisioning(Broker, Secrets, Registry, NullLogger<EventProvisioning>.Instance));
        _running = new CancellationTokenSource();
    }

    public async Task Stop()
    {
        if (Agent is null) return;
        await _running!.CancelAsync();
        foreach (var tick in _ticks)
        {
            try { await tick; }
            catch (OperationCanceledException) { }
        }
        _ticks.Clear();
        if (_loopRun is not null) await _loopRun;
        else await Agent.DisposeAsync();
        (_loopRun, Loop) = (null, null);
        Endpoints!.Dispose();
        _running.Dispose();
        Agent = null;
    }

    public async Task Restart()
    {
        await Stop();
        await Start();
    }

    /// <summary>
    /// Starts one safety rescan without waiting for it or the work it starts, as the loop would while other work is
    /// held. The tick is collected when the runtime stops.
    /// </summary>
    public void BeginTick()
    {
        var token = _running!.Token;
        _ticks.Add(Task.Run(() => Agent!.Tick(token)));
    }

    private readonly List<Task> _ticks = [];

    /// <summary>One safety rescan, then waits for the work it started.</summary>
    public async Task Rescan()
    {
        await Agent!.Tick(_running!.Token);
        await Agent.Settle();
    }

    public WidgetStatus? Status(string id) => Registry.Read().ToContract().Widgets.SingleOrDefault(widget => widget.Id == id);

    /// <summary>Rescans until the widget reaches the state, failing after a bounded number of scans.</summary>
    public async Task<WidgetStatus> Until(string id, string state, int scans = 20)
    {
        for (var scan = 0; scan < scans; scan++)
        {
            if (Status(id)?.State == state) return Status(id)!;
            await Rescan();
        }
        throw new TimeoutException($"Widget {id} did not become {state}; it is {Status(id)?.State ?? "absent"}. Logs: " +
            string.Join(" | ", Registry.Read().Logs.Select(log => log.Id + ": " + log.Message)));
    }

    public async Task<InstallationRecord> Installation(string id) =>
        (await Catalog.Installations(CancellationToken.None)).Single(record => record.Release.Manifest.Id == id);

    public async ValueTask DisposeAsync()
    {
        await Stop();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }
}
