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
        /// <summary>A container that already exists under some name, as Podman would report it.</summary>
        public ContainerObservation? Existing { get; set; }
        public Task LoadImage(string archive, CancellationToken token) { Calls.Add("load " + archive); return Task.CompletedTask; }
        public Task TagImage(string source, string target, CancellationToken token) { Calls.Add($"tag {source} {target}"); return Task.CompletedTask; }
        public Task StartContainer(ContainerSpec spec, CancellationToken token)
        {
            Calls.Add("start " + spec.Name);
            if (Existing?.Name == spec.Name) throw new InvalidOperationException("Podman run: name in use " + spec.Name);
            Started = spec;
            Existing = new(spec.Name, true, spec.Labels);
            return Task.CompletedTask;
        }
        public Task<string> PublishedAddress(string container, int containerPort, CancellationToken token) { Calls.Add($"port {container} {containerPort}"); return Task.FromResult("http://127.0.0.1:41000"); }
        public Task<ContainerObservation?> Inspect(string container, CancellationToken token) => Task.FromResult(Existing?.Name == container ? Existing : null);
        public Task<IReadOnlyList<ContainerObservation>> ListLabelled(string label, string value, CancellationToken token) => Task.FromResult<IReadOnlyList<ContainerObservation>>([]);
        public Task RemoveContainer(string container, CancellationToken token)
        {
            Calls.Add("rm " + container);
            if (Existing?.Name == container) Existing = null;
            return Task.CompletedTask;
        }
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
    private static readonly RuntimeIdentity Owner = new("r00000000000000aa");
    private static readonly InstallationId Id = new("i0000000000000001");
    private static readonly InstallationRecord Installation = new(Id, "C:/approved/calc", Release, "C:/cache/image.tar",
        "https://i0000000000000001.dev.localhost:7443", "test-i0000000000000001", "localhost/test-i0000000000000001:installed", InstallationPhase.Installing);

    private static (Containers Containers, Registry Registry, FakeRuntime Runtime, FakeProbe Probe) Create(WidgetManifest? served)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Shell:ResourcePrefix"] = "test", ["Shell:Origin"] = "https://shell.dev.localhost:7443",
        }).Build();
        var registry = new Registry();
        var runtime = new FakeRuntime();
        var probe = new FakeProbe(served);
        return (new Containers(configuration, registry, runtime, probe, new TestSecrets()), registry, runtime, probe);
    }

    [Fact]
    public async Task ActivationImportsTagsStartsOnTheDeclaredPortAndBecomesReadyAtItsAllocatedOrigin()
    {
        var (containers, registry, runtime, _) = Create(Manifest);
        await containers.Activate(Verified, Installation, Owner, "C:/cache/image.tar", CancellationToken.None);
        Assert.Equal(["load C:/cache/image.tar", "tag localhost/calc:1.0.0 localhost/test-i0000000000000001:installed", "start test-i0000000000000001", "port test-i0000000000000001 9090"], runtime.Calls);
        Assert.Equal(new ContainerSpec("test-i0000000000000001", "localhost/test-i0000000000000001:installed", 9090, runtime.Started!.Environment, runtime.Started.Labels), runtime.Started);
        Assert.Equal("https://shell.dev.localhost:7443", runtime.Started.Environment["MYSHELL_SHELL_ORIGIN"]);
        Assert.Equal(OwnershipLabels.For(Owner, Id), runtime.Started.Labels);
        var status = registry.Read().Widgets.Single().ToStatus();
        Assert.Equal(("ready", Installation.Origin, "test-i0000000000000001"), (status.State, status.Origin, status.Container));
        Assert.Equal("http://127.0.0.1:41000", containers.Address("calc"));
    }

    [Fact]
    public async Task AWidgetDeclaringEventsJoinsTheBrokerNetworkWithItsOwnCredentials()
    {
        var (containers, _, runtime, _) = Create(Manifest);
        var access = new WidgetEventAccess("test-events", new Dictionary<string, string> { ["Events__Url"] = "nats://broker:4222", ["Events__User"] = "calc", ["Events__Password"] = "secret" });
        await containers.Activate(Verified, Installation, Owner, "C:/cache/image.tar", CancellationToken.None, access);
        Assert.Equal("test-events", runtime.Started!.Network);
        Assert.Equal("secret", runtime.Started.Environment["Events__Password"]);
        Assert.Equal("calc", runtime.Started.Environment["Events__User"]);
        Assert.Equal("https://shell.dev.localhost:7443", runtime.Started.Environment["MYSHELL_SHELL_ORIGIN"]);
    }

    [Fact]
    public async Task AWidgetWithoutEventsIsStartedAsBeforeOffTheBrokerNetwork()
    {
        var (containers, _, runtime, _) = Create(Manifest);
        await containers.Activate(Verified, Installation, Owner, "C:/cache/image.tar", CancellationToken.None);
        Assert.Null(runtime.Started!.Network);
        Assert.DoesNotContain(runtime.Started.Environment.Keys, key => key.StartsWith("Events__", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AServedManifestThatDiffersFromTheReleaseRemovesOnlyTheAttemptsOwnResources()
    {
        var (containers, registry, runtime, _) = Create(Manifest with { Title = "Impostor" });
        await Assert.ThrowsAsync<InvalidDataException>(() => containers.Activate(Verified, Installation, Owner, "C:/cache/image.tar", CancellationToken.None));
        Assert.Equal(["rm test-i0000000000000001", "rmi localhost/test-i0000000000000001:installed"], runtime.Calls.TakeLast(2));
        Assert.DoesNotContain(registry.Read().Widgets, widget => widget.Lifecycle is WidgetLifecycle.Ready);
        Assert.Null(containers.Address("calc"));
    }

    [Fact]
    public async Task AFailedActivationNeverRemovesAContainerItDoesNotOwn()
    {
        var (containers, _, runtime, _) = Create(Manifest);
        runtime.Existing = new(Installation.Container, true, new Dictionary<string, string>());
        await Assert.ThrowsAsync<InvalidOperationException>(() => containers.Activate(Verified, Installation, Owner, "C:/cache/image.tar", CancellationToken.None));
        Assert.DoesNotContain("rm " + Installation.Container, runtime.Calls);
        Assert.NotNull(runtime.Existing);
    }

    [Fact]
    public async Task HealthLossAndRecoveryMoveBetweenUnavailableAndReady()
    {
        var (containers, registry, _, probe) = Create(Manifest);
        await containers.Activate(Verified, Installation, Owner, "C:/cache/image.tar", CancellationToken.None);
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
        await containers.Activate(Verified, Installation, Owner, "C:/cache/image.tar", CancellationToken.None);
        var widget = registry.Read().Widgets.Single();
        await containers.Remove(widget with { Lifecycle = WidgetLifecycle.BeginRemoval(widget.Lifecycle) }, CancellationToken.None);
        Assert.Equal(["rm test-i0000000000000001", "rmi localhost/test-i0000000000000001:installed"], runtime.Calls.TakeLast(2));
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
