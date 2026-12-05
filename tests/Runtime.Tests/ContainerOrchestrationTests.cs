using Microsoft.Extensions.Configuration;
using MyShell.Runtime;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using Xunit;

namespace Runtime.Tests;

/// <summary>Activation, health and removal orchestration against fake container-runtime and probe ports: no Podman.</summary>
public class ContainerOrchestrationTests
{
    private sealed class FakeRuntime : IContainerRuntime
    {
        public List<string> Calls { get; } = [];
        public ContainerSpec? Started { get; private set; }
        public Task LoadImage(string archive, CancellationToken token) { Calls.Add("load " + archive); return Task.CompletedTask; }
        public Task TagImage(string source, string target, CancellationToken token) { Calls.Add($"tag {source} {target}"); return Task.CompletedTask; }
        public Task StartContainer(ContainerSpec spec, CancellationToken token) { Calls.Add("start " + spec.Name); Started = spec; return Task.CompletedTask; }
        public Task<string> PublishedAddress(string container, int containerPort, CancellationToken token) { Calls.Add($"port {container} {containerPort}"); return Task.FromResult("http://127.0.0.1:41000"); }
        public Task<ContainerObservation?> Inspect(string container, CancellationToken token) => Task.FromResult<ContainerObservation?>(null);
        public Task<IReadOnlyList<ContainerObservation>> ListLabelled(string label, string value, CancellationToken token) => Task.FromResult<IReadOnlyList<ContainerObservation>>([]);
        public Task RemoveContainer(string container, CancellationToken token) { Calls.Add("rm " + container); return Task.CompletedTask; }
        public Task RemoveImage(string image, CancellationToken token) { Calls.Add("rmi " + image); return Task.CompletedTask; }
    }

    private sealed class FakeProbe(WidgetManifest? served) : IWidgetProbe
    {
        public bool Healthy { get; set; } = true;
        public Task<bool> IsHealthy(string address, string healthPath, CancellationToken token) => Task.FromResult(Healthy && address == "http://127.0.0.1:41000" && healthPath == "/ready");
        public Task<WidgetManifest?> ReadManifest(string address, string manifestPath, CancellationToken token) => Task.FromResult(manifestPath == "/manifest" ? served : null);
    }

    private static readonly WidgetManifest Manifest = new(1, "calc", "Calc", "1.0.0", [new WidgetView("main", "Calc", "/", [])], []);
    private static readonly WidgetRelease Release = new(1, Manifest, new WidgetHosting(9090, "/ready", "/manifest"), "localhost/calc:1.0.0", new string('A', 64));
    private static readonly InstalledWidget Verified = new("calc", "Calc", "1.0.0", "C:/approved/calc", Release.Image, new WidgetLifecycle.Starting(null));

    private static (Containers Containers, Registry Registry, FakeRuntime Runtime, FakeProbe Probe) Create(WidgetManifest? served)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Shell:ResourcePrefix"] = "test", ["Shell:Origin"] = "https://shell.dev.localhost:7443",
        }).Build();
        var registry = new Registry();
        var runtime = new FakeRuntime();
        var probe = new FakeProbe(served);
        return (new Containers(configuration, registry, runtime, probe), registry, runtime, probe);
    }

    [Fact]
    public async Task ActivationImportsTagsStartsOnTheDeclaredPortAndBecomesReadyAtItsOrigin()
    {
        var (containers, registry, runtime, _) = Create(Manifest);
        await containers.Activate(Verified, Release, "C:/cache/image.tar", CancellationToken.None);
        Assert.Equal(["load C:/cache/image.tar", "tag localhost/calc:1.0.0 localhost/test-calc:installed", "start test-calc", "port test-calc 9090"], runtime.Calls);
        Assert.Equal(new ContainerSpec("test-calc", "localhost/test-calc:installed", 9090, runtime.Started!.Environment, runtime.Started.Labels), runtime.Started);
        Assert.Equal("https://shell.dev.localhost:7443", runtime.Started.Environment["MYSHELL_SHELL_ORIGIN"]);
        var status = registry.Read().Widgets.Single().ToStatus();
        Assert.Equal(("ready", "https://calc.dev.localhost:7443", "test-calc"), (status.State, status.Origin, status.Container));
        Assert.Equal("http://127.0.0.1:41000", containers.Address("calc"));
    }

    [Fact]
    public async Task AServedManifestThatDiffersFromTheReleaseRemovesOnlyTheAttemptsOwnResources()
    {
        var (containers, registry, runtime, _) = Create(Manifest with { Title = "Impostor" });
        await Assert.ThrowsAsync<InvalidDataException>(() => containers.Activate(Verified, Release, "C:/cache/image.tar", CancellationToken.None));
        Assert.Equal(["rm test-calc", "rmi localhost/test-calc:installed"], runtime.Calls.TakeLast(2));
        Assert.DoesNotContain(registry.Read().Widgets, widget => widget.Lifecycle is WidgetLifecycle.Ready);
        Assert.Null(containers.Address("calc"));
    }

    [Fact]
    public async Task HealthLossAndRecoveryMoveBetweenUnavailableAndReady()
    {
        var (containers, registry, _, probe) = Create(Manifest);
        await containers.Activate(Verified, Release, "C:/cache/image.tar", CancellationToken.None);
        probe.Healthy = false;
        await containers.Refresh(registry.Read().Widgets.Single(), CancellationToken.None);
        Assert.IsType<WidgetLifecycle.Unavailable>(registry.Read().Widgets.Single().Lifecycle);
        probe.Healthy = true;
        await containers.Refresh(registry.Read().Widgets.Single(), CancellationToken.None);
        Assert.IsType<WidgetLifecycle.Ready>(registry.Read().Widgets.Single().Lifecycle);
    }

    [Fact]
    public async Task RemovalCleansUpTheDeploymentAndLeavesNoOrigin()
    {
        var (containers, registry, runtime, _) = Create(Manifest);
        await containers.Activate(Verified, Release, "C:/cache/image.tar", CancellationToken.None);
        var widget = registry.Read().Widgets.Single();
        await containers.Remove(widget with { Lifecycle = WidgetLifecycle.BeginRemoval(widget.Lifecycle) }, CancellationToken.None);
        Assert.Equal(["rm test-calc", "rmi localhost/test-calc:installed"], runtime.Calls.TakeLast(2));
        var status = registry.Read().Widgets.Single().ToStatus();
        Assert.Equal(("removed", null), (status.State, status.Origin));
        Assert.Null(containers.Address("calc"));
    }

    [Fact]
    public async Task RemovingAReleaseThatNeverDeployedTouchesNoContainer()
    {
        var (containers, _, runtime, _) = Create(Manifest);
        await containers.Remove(Verified with { Lifecycle = WidgetLifecycle.BeginRemoval(new WidgetLifecycle.Failed("bad")) }, CancellationToken.None);
        Assert.Empty(runtime.Calls);
    }
}
