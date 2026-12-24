using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyShell.Runtime;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using Xunit;

namespace Runtime.Tests;

/// <summary>When the loop ticks: on settled folder notifications, and on the safety-rescan interval.</summary>
public class RuntimeLoopTests
{
    private sealed class NotifyingSource : IReleaseSource
    {
        private Action? _changed;
        public int Scans { get; private set; }
        public void Notify() => _changed?.Invoke();
        public IReadOnlyList<FolderScan> Scan() { Scans++; return []; }
        public bool Exists(string folder) => false;
        public Task<string> ReadDeclaration(string folder, CancellationToken token) => throw new NotSupportedException();
        public string Archive(string folder) => throw new NotSupportedException();
        public IDisposable Watch(Action changed) { _changed = changed; return new Unsubscribe(() => _changed = null); }
        private sealed class Unsubscribe(Action action) : IDisposable { public void Dispose() => action(); }
    }

    private sealed class EmptyCatalog : IInstallationCatalog
    {
        public Task<RuntimeIdentity> RuntimeIdentity(CancellationToken token) => Task.FromResult(new RuntimeIdentity("r0000000000000001"));
        public Task<IReadOnlyList<InstallationRecord>> Installations(CancellationToken token) => Task.FromResult<IReadOnlyList<InstallationRecord>>([]);
        public Task Save(InstallationRecord installation, CancellationToken token) => Task.CompletedTask;
        public Task Delete(InstallationId id, CancellationToken token) => Task.CompletedTask;
        public Task<IReadOnlyList<RejectedRelease>> Rejections(CancellationToken token) => Task.FromResult<IReadOnlyList<RejectedRelease>>([]);
        public Task Reject(RejectedRelease rejection, CancellationToken token) => Task.CompletedTask;
        public Task ForgetRejection(string releaseFolder, CancellationToken token) => Task.CompletedTask;
    }

    private sealed class NoContainers : IContainerRuntime
    {
        /// <summary>Listing owned containers fails this many times, as when the Podman socket refuses connections.</summary>
        public int UnreachableListings { get; set; }
        public Task LoadImage(string archive, CancellationToken token) => Task.CompletedTask;
        public Task TagImage(string source, string target, CancellationToken token) => Task.CompletedTask;
        public Task StartContainer(ContainerSpec spec, CancellationToken token) => Task.CompletedTask;
        public Task<string> PublishedAddress(string container, int containerPort, CancellationToken token) => Task.FromResult("");
        public Task<ContainerObservation?> Inspect(string container, CancellationToken token) => Task.FromResult<ContainerObservation?>(null);
        public Task<IReadOnlyList<ContainerObservation>> ListLabelled(string label, string value, CancellationToken token) =>
            UnreachableListings-- > 0 ? throw new InvalidOperationException("Podman ps: Cannot connect to Podman.") : Task.FromResult<IReadOnlyList<ContainerObservation>>([]);
        public Task RemoveContainer(string container, CancellationToken token) => Task.CompletedTask;
        public Task RemoveImage(string image, CancellationToken token) => Task.CompletedTask;
    }

    private sealed class NoProbe : IWidgetProbe
    {
        public Task<bool> IsHealthy(string address, string healthPath, CancellationToken token) => Task.FromResult(false);
        public Task<WidgetManifest?> ReadManifest(string address, string manifestPath, CancellationToken token) => Task.FromResult<WidgetManifest?>(null);
    }

    private sealed class NoCache : IReleaseCache
    {
        public Task<string> Store(InstallationId installation, string archive, WidgetRelease release, CancellationToken token) => throw new NotSupportedException();
        public CachedRelease? Find(InstallationId installation) => null;
        public void Delete(InstallationId installation) { }
    }

    private sealed class NoVerifier : IReleaseVerifier
    {
        public Task<bool> Matches(string archive, string sha256, CancellationToken token) => Task.FromResult(false);
    }

    private static (RuntimeLoop Loop, NotifyingSource Source, FakeTimeProvider Time, Containers Containers) Create() => Create(new NoContainers(), new Registry());

    private static (RuntimeLoop Loop, NotifyingSource Source, FakeTimeProvider Time, Containers Containers) Create(NoContainers runtime, Registry registry)
    {
        var source = new NotifyingSource();
        var time = new FakeTimeProvider();
        var configuration = new ConfigurationBuilder().Build();
        var containers = new Containers(configuration, registry, runtime, new NoProbe(), new TestSecrets());
        var agent = new RuntimeAgent(source, new NoVerifier(), new NoCache(), new EmptyCatalog(), runtime, registry, containers,
            new AllocationSettings(new Uri("https://shell.dev.localhost:7443"), "test"), RuntimeLimits.Default, NullLogger<RuntimeAgent>.Instance);
        return (new RuntimeLoop(agent, source, time, RuntimeLoopOptions.Default), source, time, containers);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    [Fact]
    public async Task ItTicksAtStartThenEveryRescanIntervalWithoutNotifications()
    {
        var (loop, _, time, containers) = Create();
        using var stop = new CancellationTokenSource();
        var run = loop.Run(stop.Token);
        await Until(() => loop.Ticks == 1);
        time.Advance(TimeSpan.FromSeconds(4.9));
        await Task.Delay(100);
        Assert.Equal(1, loop.Ticks);
        time.Advance(TimeSpan.FromSeconds(0.1));
        await Until(() => loop.Ticks == 2);
        await stop.CancelAsync();
        await run;
        containers.Dispose();
    }

    [Fact]
    public async Task ANotificationTicksOnceAfterTheDebounceWithoutWaitingForTheInterval()
    {
        var (loop, source, time, containers) = Create();
        using var stop = new CancellationTokenSource();
        var run = loop.Run(stop.Token);
        await Until(() => loop.Ticks == 1);
        source.Notify();
        source.Notify();
        time.Advance(TimeSpan.FromMilliseconds(100));
        source.Notify();
        await Task.Delay(100);
        Assert.Equal(1, loop.Ticks);
        time.Advance(TimeSpan.FromMilliseconds(250));
        await Until(() => loop.Ticks == 2);
        // Notifications during the settle period were coalesced into that tick: no second settle-and-tick follows.
        time.Advance(TimeSpan.FromMilliseconds(250));
        await Task.Delay(150);
        Assert.Equal(2, loop.Ticks);
        await stop.CancelAsync();
        await run;
        containers.Dispose();
    }

    [Fact]
    public async Task StoppingTheLoopStopsWatching()
    {
        var (loop, source, _, containers) = Create();
        using var stop = new CancellationTokenSource();
        var run = loop.Run(stop.Token);
        await Until(() => loop.Ticks == 1);
        await stop.CancelAsync();
        await run;
        var scans = source.Scans;
        source.Notify();
        await Task.Delay(100);
        Assert.Equal(scans, source.Scans);
        containers.Dispose();
    }

    [Fact]
    public async Task AFailedStartUpReconciliationIsLoggedAndRetriedWithoutStoppingTheLoop()
    {
        var registry = new Registry();
        var (loop, source, time, containers) = Create(new NoContainers { UnreachableListings = 1 }, registry);
        using var stop = new CancellationTokenSource();
        var run = loop.Run(stop.Token);
        await Until(() => registry.Read().Logs.Any(log => log.Message.Contains("Cannot connect to Podman", StringComparison.Ordinal)));
        await Task.Delay(100);
        Assert.False(run.IsCompleted, "The loop stopped when start-up reconciliation failed.");
        // Nothing is planned before start-up reconciliation succeeds, so no installation is duplicated.
        Assert.Equal((0, 0), (loop.Ticks, source.Scans));
        time.Advance(RuntimeLoopOptions.Default.RescanInterval);
        await Until(() => loop.Ticks == 1);
        Assert.Equal(1, source.Scans);
        await stop.CancelAsync();
        await run;
        containers.Dispose();
    }
}
