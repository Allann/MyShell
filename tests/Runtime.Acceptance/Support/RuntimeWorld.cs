using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MyShell.Runtime;
using MyShell.Runtime.Domain;
using MyShell.Runtime.Infrastructure;
using MyShell.WidgetContracts;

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

    public RuntimeWorld()
    {
        Containers = new SimulatedContainers(Effects);
        Probe = new SimulatedProbe(Containers, Effects, image => _manifests.GetValueOrDefault(image));
    }

    public EffectLog Effects { get; } = new();
    public SimulatedContainers Containers { get; }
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

    public static WidgetManifest ManifestFor(string id) =>
        new(1, id, "Widget " + id, "1.0.0", [new WidgetView("main", "Widget " + id, "/", [])], []);

    /// <summary>Publishes a complete approved release folder for the widget: archive first, release.json last.</summary>
    public async Task<string> Publish(string id, int containerPort = 8080)
    {
        var folder = Path.Combine(Approved, id);
        Directory.CreateDirectory(folder);
        var image = "localhost/" + id + ":1.0.0";
        var archive = SimulatedContainers.ArchiveFor(image);
        await File.WriteAllBytesAsync(Path.Combine(folder, "image.tar"), archive);
        var manifest = ManifestFor(id);
        _manifests[image] = manifest;
        var release = new WidgetRelease(1, manifest, new WidgetHosting(containerPort, "/health", "/widget.json"), image, Convert.ToHexString(SHA256.HashData(archive)));
        await File.WriteAllTextAsync(Path.Combine(folder, "release.json"), JsonSerializer.Serialize(release, WidgetContractJson.Options));
        return folder;
    }

    public async Task Start()
    {
        if (Agent is not null) throw new InvalidOperationException("The runtime is already running.");
        Registry = new Registry();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Shell:Origin"] = ShellOrigin, ["Shell:ResourcePrefix"] = Prefix,
        }).Build();
        Endpoints = new MyShell.Runtime.Containers(configuration, Registry, Containers, Probe);
        Agent = new RuntimeAgent(new FolderReleaseSource(Approved), new RecordingVerifier(new Sha256ReleaseVerifier(), Effects), Cache, Catalog,
            Containers, Registry, Endpoints, Allocation, NullLogger<RuntimeAgent>.Instance);
        _running = new CancellationTokenSource();
        await Agent.Start(_running.Token);
    }

    public async Task Stop()
    {
        if (Agent is null) return;
        await _running!.CancelAsync();
        await Agent.DisposeAsync();
        Endpoints!.Dispose();
        _running.Dispose();
        Agent = null;
    }

    public async Task Restart()
    {
        await Stop();
        await Start();
    }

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
