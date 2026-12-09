using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;

namespace MyShell.Runtime;

/// <summary>How much installation and health work may run at once, whatever the number of widgets.</summary>
public sealed record RuntimeLimits(int Installations, int HealthProbes)
{
    public static RuntimeLimits Default { get; } = new(4, 4);
}

/// <summary>
/// Executor of the reconciler. On start it reconciles the installation catalog with the approved folder and the
/// containers this runtime owns; on each tick it applies <see cref="Reconciler.Plan"/> to the approved folder.
/// Ownership is proved only by this runtime's label, never by a container name.
/// </summary>
public sealed class RuntimeAgent(
    IReleaseSource source, IReleaseVerifier verifier, IReleaseCache cache, IInstallationCatalog catalog,
    IContainerRuntime runtime, Registry registry, Containers containers, AllocationSettings allocation, RuntimeLimits limits,
    ILogger<RuntimeAgent> logger, EventProvisioning? events = null) : IAsyncDisposable
{
    private sealed record Job(CancellationTokenSource Stop, Task Work);

    private readonly ConcurrentDictionary<string, Job> _jobs = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Task> _removals = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _completedRemovals = new();
    // Widget id → the approved release folder that owns it. Claimed atomically, so of two simultaneous releases with
    // the same id exactly one installs; the claim ends when that folder's installation fails or is cleaned up.
    private readonly ConcurrentDictionary<string, string> _owners = new(StringComparer.Ordinal);
    private Tracking _tracking = Tracking.Empty;
    private RuntimeIdentity? _owner;
    public RuntimeLimits Limits { get; } = limits;
    private readonly SemaphoreSlim _installationSlots = new(limits.Installations, limits.Installations);
    private Task _healthCycle = Task.CompletedTask;

    private RuntimeIdentity Owner => _owner ?? throw new InvalidOperationException("The runtime agent has not started.");

    /// <summary>
    /// Start-up reconciliation: removes orphan containers labelled with this runtime's identity, uninstalls
    /// installations whose approved folder is gone, and adopts, recreates or fails each remaining installation.
    /// </summary>
    public async Task Start(CancellationToken token)
    {
        _owner = await catalog.RuntimeIdentity(token);
        var installations = await catalog.Installations(token);
        var known = installations.Select(installation => installation.Id.Value).ToHashSet(StringComparer.Ordinal);
        foreach (var orphan in await runtime.ListLabelled(OwnershipLabels.Runtime, Owner.Value, token))
        {
            if (orphan.Labels.TryGetValue(OwnershipLabels.Installation, out var id) && known.Contains(id)) continue;
            await runtime.RemoveContainer(orphan.Name, token);
            registry.Log("runtime", "Removed orphan owned container " + orphan.Name);
        }

        // Reconnects to the broker, restarting it if needed, before any widget is recreated.
        await Provision(token);
        foreach (var installation in installations)
        {
            if (installation.Phase == InstallationPhase.Uninstalling || !source.Exists(installation.ReleaseFolder))
            {
                await Uninstall(installation, token);
                registry.Log(installation.Release.Manifest.Id, "Approved release removed while stopped; uninstalled");
                continue;
            }
            Track(installation.ReleaseFolder);
            _owners[installation.Release.Manifest.Id] = installation.ReleaseFolder;
            await Resume(installation, token);
        }

        foreach (var rejection in await catalog.Rejections(token))
            await RestoreRejection(rejection, token);
    }

    private void Track(string folder) =>
        _tracking = _tracking with { Tracked = _tracking.Tracked.SetItem(folder, new TrackedRelease(PartialReported: false)) };

    /// <summary>A release rejected before the restart stays rejected, and visible, until its folder is removed.</summary>
    private async Task RestoreRejection(RejectedRelease rejection, CancellationToken token)
    {
        if (!source.Exists(rejection.ReleaseFolder))
        {
            await catalog.ForgetRejection(rejection.ReleaseFolder, token);
            return;
        }
        Track(rejection.ReleaseFolder);
        if (_owners.TryGetValue(rejection.WidgetId, out var owner) && owner != rejection.ReleaseFolder)
            registry.Log(rejection.WidgetId, "Release in " + rejection.ReleaseFolder + " remains rejected: " + rejection.Error);
        else
            registry.Put(new InstalledWidget(rejection.WidgetId, rejection.Title, rejection.Version, rejection.ReleaseFolder, rejection.Image,
                new WidgetLifecycle.Failed(rejection.Error)));
    }

    /// <summary>
    /// Start-up reconciliation that survives an unavailable dependency (Podman refusing connections, an unreadable
    /// catalog or folder): the failure is logged and false is returned so the caller retries at its next trigger.
    /// Retrying is safe because every start-up step is idempotent.
    /// </summary>
    public async Task<bool> TryStart(CancellationToken token)
    {
        try
        {
            await Start(token);
            return true;
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or UnauthorizedAccessException
            or System.Data.Common.DbException or HttpRequestException or TimeoutException
            || (error is OperationCanceledException && !token.IsCancellationRequested))
        {
            logger.LogWarning(error, "Start-up reconciliation failed; retrying at the next trigger");
            registry.Log("runtime", "Start-up reconciliation failed; retrying: " + error.Message);
            return false;
        }
    }

    /// <summary>One safety rescan: applies the reconciliation plan for the approved folder and probes installed widgets.</summary>
    public async Task Tick(CancellationToken token)
    {
        while (_completedRemovals.TryDequeue(out var folder)) _tracking = _tracking.RemovalCompleted(folder);
        var plan = Reconciler.Plan(source.Scan(), _tracking, registry.Read().Widgets);
        _tracking = plan.Next;
        // Withdrawals start after the whole plan is applied, so their widgets are already marked removing.
        var withdrawals = new List<string>();
        var probes = new List<string>();
        foreach (var action in plan.Actions)
        {
            switch (action)
            {
                case ReconcileAction.Install install:
                    StartJob(install.Folder, stop => Install(install.Folder, stop), token);
                    break;
                case ReconcileAction.Withdraw withdraw:
                    withdrawals.Add(withdraw.Folder);
                    break;
                case ReconcileAction.MarkRemoving mark when Widget(mark.WidgetId) is { } widget:
                    registry.Put(widget with { Lifecycle = WidgetLifecycle.BeginRemoval(widget.Lifecycle) });
                    registry.Log(widget.Id, "Release removed; container cleanup starting");
                    break;
                case ReconcileAction.ReportPartialRelease partial:
                    var reported = registry.Read().Widgets.FirstOrDefault(widget => widget.ReleasePath == partial.Folder)?.Id ?? Path.GetFileName(partial.Folder);
                    registry.Log(reported, "Invalid release: files missing; running widget retained");
                    break;
                case ReconcileAction.ProbeHealth probe:
                    probes.Add(probe.WidgetId);
                    break;
            }
        }
        foreach (var folder in withdrawals) _removals[folder] = Withdraw(folder);
        // A health cycle still running (a slow probe) is not stacked on: the next tick probes again.
        if (_healthCycle.IsCompleted) _healthCycle = ProbeHealth(probes, token);
        await RecordInstalled(token);
        if (events?.Pending == true) await Provision(token);
    }

    /// <summary>Probes widgets with at most <see cref="RuntimeLimits.HealthProbes"/> probes in flight, however many widgets there are.</summary>
    private Task ProbeHealth(IReadOnlyList<string> ids, CancellationToken token) =>
        Parallel.ForEachAsync(ids, new ParallelOptions { MaxDegreeOfParallelism = Limits.HealthProbes, CancellationToken = token }, async (id, ct) =>
        {
            if (Widget(id) is { } widget) await containers.Refresh(widget, ct);
        });

    /// <summary>Waits for in-flight installations and removals.</summary>
    public async Task Settle()
    {
        foreach (var work in _jobs.Values.Select(job => job.Work).Concat(_removals.Values).Append(_healthCycle).ToArray()) await Observe(work);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var job in _jobs.Values) await job.Stop.CancelAsync();
        await Settle();
        foreach (var job in _jobs.Values) job.Stop.Dispose();
        _jobs.Clear();
        _installationSlots.Dispose();
    }

    private InstalledWidget? Widget(string id) => registry.Read().Widgets.SingleOrDefault(widget => widget.Id == id);

    /// <summary>Starts installation work for the folder; at most <see cref="RuntimeLimits.Installations"/> run at once, the rest wait for a slot.</summary>
    private void StartJob(string folder, Func<CancellationToken, Task> work, CancellationToken token)
    {
        var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        _jobs[folder] = new(stop, WithSlot(work, stop.Token));
    }

    private async Task WithSlot(Func<CancellationToken, Task> work, CancellationToken token)
    {
        await _installationSlots.WaitAsync(token);
        try { await work(token); }
        finally { _installationSlots.Release(); }
    }

    /// <summary>Reuses the installation's owned container, recreates a missing one from the verified cache, or fails.</summary>
    private async Task Resume(InstallationRecord installation, CancellationToken token)
    {
        var widget = Placeholder(installation);
        registry.Put(widget);
        var existing = await runtime.Inspect(installation.Container, token);
        if (existing is not null && !OwnershipLabels.OwnedBy(existing, Owner))
        {
            Fail(widget, $"Container {installation.Container} is not owned by this runtime; it was left untouched.");
            return;
        }
        if (existing is not null)
        {
            await containers.Adopt(widget, installation, token);
            return;
        }
        StartJob(installation.ReleaseFolder, stop => Recreate(widget, installation, stop), token);
    }

    private async Task Recreate(InstalledWidget widget, InstallationRecord installation, CancellationToken token)
    {
        await Guard(widget, token, async () =>
        {
            var cached = cache.Find(installation.Id) ?? throw new InvalidDataException("Cached release is missing; the container cannot be recreated.");
            if (cached.Release is null || !SameRelease(cached.Release, installation.Release))
                throw new InvalidDataException("Cached release is inconsistent with the installation; the container cannot be recreated.");
            if (!await verifier.Matches(cached.Archive, installation.Release.Sha256, token))
                throw new InvalidDataException("Cached release changed since its image was validated; the container cannot be recreated.");
            registry.Log(widget.Id, "Cached release verified; recreating missing container");
            await containers.Activate(widget, installation, Owner, cached.Archive, token, events?.Access(installation));
        });
    }

    /// <summary>Validates a newly approved release, allocates an installation, caches the release and activates it.</summary>
    private async Task Install(string folder, CancellationToken token)
    {
        var name = Path.GetFileName(folder);
        var widget = new InstalledWidget(name, name, "", folder, null, new WidgetLifecycle.Starting(null));
        InstallationRecord? installation = null;
        registry.Log(name, "Release detected");
        await Guard(widget, token, async () =>
        {
            var release = JsonSerializer.Deserialize<WidgetRelease>(await source.ReadDeclaration(folder, token), WidgetContractJson.Options);
            var problems = WidgetContractValidation.Validate(release);
            if (problems.Count > 0) throw new InvalidDataException(string.Join(" ", problems.Select(problem => problem.Message)));
            widget = widget with { Id = release!.Manifest.Id, Title = release.Manifest.Title, Version = release.Manifest.Version, ReleaseImage = release.Image };
            var owner = _owners.GetOrAdd(widget.Id, folder);
            if (owner != folder)
            {
                // The installed widget's registry entry, container and origin are left exactly as they are.
                var problem = $"Duplicate widget identity '{widget.Id}': the release in {folder} is rejected because the widget is installed from {owner}.";
                registry.Log(widget.Id, problem);
                logger.LogWarning("{Problem}", problem);
                await catalog.Reject(new(folder, widget.Id, widget.Title, widget.Version, widget.ReleaseImage, problem), token);
                return;
            }
            registry.Put(widget);
            var archive = source.Archive(folder);
            await Verify(archive, release.Sha256, token);
            registry.Log(widget.Id, "SHA-256 verified before local copy");
            var id = InstallationId.New(() => RandomNumberGenerator.GetBytes(8));
            var cached = await cache.Store(id, archive, release, token);
            installation = new(id, folder, release, cached, allocation.Origin(id), allocation.Container(id), allocation.OwnedImage(id), InstallationPhase.Installing);
            await Verify(cached, release.Sha256, token);
            registry.Log(widget.Id, "SHA-256 verified after local copy");
            await catalog.Save(installation, token);
            // The widget's user, stream and consumers exist before it first starts.
            await Provision(token);
            await containers.Activate(widget, installation, Owner, cached, token, events?.Access(installation));
            await catalog.Save(installation with { Phase = InstallationPhase.Installed }, token);
        }, onFailure: async error =>
        {
            _owners.TryRemove(new KeyValuePair<string, string>(widget.Id, folder));
            await Forget(installation);
            if (installation is not null) await Provision(CancellationToken.None);
            await catalog.Reject(new(folder, widget.Id, widget.Title, widget.Version, widget.ReleaseImage, error), CancellationToken.None);
        });
    }

    /// <summary>A failed installation leaves nothing behind to retry: its cache and catalog entry are discarded.</summary>
    private async Task Forget(InstallationRecord? installation)
    {
        if (installation is null) return;
        cache.Delete(installation.Id);
        await catalog.Delete(installation.Id, CancellationToken.None);
    }

    private async Task Withdraw(string folder)
    {
        if (_jobs.TryRemove(folder, out var job))
        {
            await job.Stop.CancelAsync();
            await Observe(job.Work);
            job.Stop.Dispose();
        }
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            await catalog.ForgetRejection(folder, cleanup.Token);
            var installation = (await catalog.Installations(cleanup.Token)).SingleOrDefault(record => record.ReleaseFolder == folder);
            if (installation is not null) await catalog.Save(installation with { Phase = InstallationPhase.Uninstalling }, cleanup.Token);
            foreach (var widget in registry.Read().Widgets.Where(widget => widget.ReleasePath == folder && widget.Lifecycle is not WidgetLifecycle.Removed))
            {
                try { await containers.Remove(widget, cleanup.Token); }
                catch (Exception error) when (error is InvalidOperationException or OperationCanceledException)
                {
                    registry.Put(widget with { Lifecycle = WidgetLifecycle.CleanupFailed(widget.Lifecycle, error.Message) });
                    registry.Log(widget.Id, "Cleanup failed: " + error.Message);
                    return;
                }
            }
            if (installation is not null) await Uninstall(installation, cleanup.Token);
            // Only after cleanup: until then the withdrawn installation still owns its widget id.
            foreach (var claim in _owners.Where(claim => claim.Value == folder)) _owners.TryRemove(claim);
        }
        finally { _completedRemovals.Enqueue(folder); }
    }

    /// <summary>Removes the installation's owned container (only if labelled as ours), owned image tag, cached release and catalog entry.</summary>
    private async Task Uninstall(InstallationRecord installation, CancellationToken token)
    {
        var existing = await runtime.Inspect(installation.Container, token);
        if (existing is not null && OwnershipLabels.OwnedBy(existing, Owner)) await runtime.RemoveContainer(installation.Container, token);
        await runtime.RemoveImage(installation.OwnedImage, token);
        cache.Delete(installation.Id);
        await catalog.Delete(installation.Id, token);
        await Provision(token);
    }

    /// <summary>Applies the broker plan for the current installations; a failure is logged and retried at the next rescan.</summary>
    private async Task Provision(CancellationToken token)
    {
        if (events is not null) await events.TryApply(await catalog.Installations(token), token);
    }

    /// <summary>An activation that was interrupted before readiness was recorded is complete once its widget is ready.</summary>
    private async Task RecordInstalled(CancellationToken token)
    {
        var ready = registry.Read().Widgets.Where(widget => widget.Lifecycle is WidgetLifecycle.Ready).Select(widget => widget.ReleasePath).ToHashSet(StringComparer.Ordinal);
        foreach (var installation in await catalog.Installations(token))
            if (installation.Phase == InstallationPhase.Installing && ready.Contains(installation.ReleaseFolder) && !_jobs.ContainsKey(installation.ReleaseFolder))
                await catalog.Save(installation with { Phase = InstallationPhase.Installed }, token);
    }

    private async Task Guard(InstalledWidget widget, CancellationToken token, Func<Task> work, Func<string, Task>? onFailure = null)
    {
        try
        {
            await work();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or JsonException or UnauthorizedAccessException or InvalidOperationException or HttpRequestException or TimeoutException || (error is OperationCanceledException && !token.IsCancellationRequested))
        {
            var failed = registry.Read().Widgets.SingleOrDefault(current => current.ReleasePath == widget.ReleasePath) ?? widget;
            Fail(failed, error.Message);
            if (onFailure is not null) await onFailure(error.Message);
        }
    }

    private void Fail(InstalledWidget widget, string error)
    {
        // A release named after another folder's widget (for example an unreadable one, known only by its folder name)
        // must not replace that widget's entry: its failure is logged instead.
        var other = Widget(widget.Id);
        if (other is null || other.ReleasePath == widget.ReleasePath || other.Lifecycle is WidgetLifecycle.Removed)
            registry.Put(widget with { Lifecycle = new WidgetLifecycle.Failed(error) });
        registry.Log(widget.Id, error);
        logger.LogWarning("Widget {Id} failed: {Message}", widget.Id, error);
    }

    private async Task Verify(string archive, string sha256, CancellationToken token)
    {
        if (!await verifier.Matches(archive, sha256, token)) throw new InvalidDataException("Image SHA-256 mismatch.");
    }

    private static InstalledWidget Placeholder(InstallationRecord installation) => new(
        installation.Release.Manifest.Id, installation.Release.Manifest.Title, installation.Release.Manifest.Version,
        installation.ReleaseFolder, installation.Release.Image, new WidgetLifecycle.Starting(null));

    private static bool SameRelease(WidgetRelease left, WidgetRelease right) =>
        JsonSerializer.Serialize(left, WidgetContractJson.Options) == JsonSerializer.Serialize(right, WidgetContractJson.Options);

    private static async Task Observe(Task task)
    {
        try { await task; }
        catch (OperationCanceledException) { }
    }
}

/// <summary>Hosts the agent through its <see cref="RuntimeLoop"/>.</summary>
public sealed class RuntimeAgentService(RuntimeLoop loop) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => loop.Run(stoppingToken);
}
