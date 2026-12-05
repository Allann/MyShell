using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using System.Text.Json;

namespace MyShell.Runtime;

public sealed class ReleaseMonitor(IReleaseSource source, IReleaseVerifier verifier, IArtifactStaging staging, Registry registry, Containers containers, ILogger<ReleaseMonitor> logger) : BackgroundService
{
    private readonly HashSet<string> _seen = [];
    private readonly HashSet<string> _invalid = [];
    private readonly Dictionary<string, (CancellationTokenSource Stop, Task Work)> _jobs = [];
    private readonly Dictionary<string, Task> _removals = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                DetectRemovals();
                DetectReleases(stoppingToken);
                await Task.WhenAll(registry.Read().Widgets.Select(widget => containers.Refresh(widget, stoppingToken)));
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
        finally
        {
            foreach (var job in _jobs.Values) job.Stop.Cancel();
            foreach (var task in _jobs.Values.Select(j => j.Work).Concat(_removals.Values)) await Observe(task);
            foreach (var job in _jobs.Values) job.Stop.Dispose();
        }
    }

    private void DetectReleases(CancellationToken token)
    {
        foreach (var scanned in source.Scan())
        {
            var folder = scanned.Folder;
            if (_removals.TryGetValue(folder, out var cleanup) && !cleanup.IsCompleted) continue;
            if (_seen.Contains(folder)) { ReportPartialDeletion(scanned); continue; }
            if (!scanned.HasRelease) continue;
            _seen.Add(folder);
            var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            _jobs[folder] = (stop, Validate(folder, stop.Token));
        }
    }

    private void ReportPartialDeletion(FolderScan scanned)
    {
        if (scanned.HasRelease && scanned.HasArchive) return;
        if (_invalid.Add(scanned.Folder)) registry.Log(Path.GetFileName(scanned.Folder), "Invalid release: files missing; running widget retained");
    }

    private void DetectRemovals()
    {
        foreach (var missing in _seen.Where(folder => !source.Exists(folder)).ToArray())
        {
            var job = _jobs[missing];
            job.Stop.Cancel();
            foreach (var widget in registry.Read().Widgets.Where(w => w.ReleasePath == missing))
            {
                registry.Put(widget with { Lifecycle = WidgetLifecycle.BeginRemoval(widget.Lifecycle) });
                registry.Log(widget.Id, "Release removed; container cleanup starting");
            }
            _removals[missing] = RemoveAfterInstallation(missing, job);
            _jobs.Remove(missing);
            _seen.Remove(missing);
            _invalid.Remove(missing);
        }
    }

    private async Task RemoveAfterInstallation(string folder, (CancellationTokenSource Stop, Task Work) job)
    {
        await Observe(job.Work);
        job.Stop.Dispose();
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        foreach (var widget in registry.Read().Widgets.Where(w => w.ReleasePath == folder))
        {
            try { await containers.Remove(widget, cleanup.Token); }
            catch (Exception error) when (error is InvalidOperationException or OperationCanceledException)
            {
                registry.Put(widget with { Lifecycle = WidgetLifecycle.CleanupFailed(widget.Lifecycle, error.Message) });
                registry.Log(widget.Id, "Cleanup failed: " + error.Message);
            }
        }
    }

    private static async Task Observe(Task task)
    {
        try { await task; }
        catch (OperationCanceledException) { }
    }

    private async Task Validate(string folder, CancellationToken token)
    {
        var id = Path.GetFileName(folder);
        InstalledWidget widget = new(id, id, "", folder, null, new WidgetLifecycle.Starting(null));
        registry.Log(id, "Release detected");
        try
        {
            var release = JsonSerializer.Deserialize<WidgetRelease>(await source.ReadDeclaration(folder, token), WidgetContractJson.Options);
            var problems = WidgetContractValidation.Validate(release);
            if (problems.Count > 0) throw new InvalidDataException(string.Join(" ", problems.Select(problem => problem.Message)));
            id = release!.Manifest.Id;
            widget = widget with { Id = id, Title = release.Manifest.Title, Version = release.Manifest.Version, ReleaseImage = release.Image };
            registry.Put(widget);
            var archive = source.Archive(folder);
            await Verify(archive, release.Sha256, token);
            registry.Log(id, "SHA-256 verified before local copy");
            using var staged = await staging.Stage(archive, token);
            await Verify(staged.Path, release.Sha256, token);
            registry.Log(id, "SHA-256 verified after local copy");
            registry.Put(widget);
            await containers.Activate(widget, release, staged.Path, token);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or JsonException or UnauthorizedAccessException or InvalidOperationException or HttpRequestException || (error is OperationCanceledException && !token.IsCancellationRequested))
        {
            registry.Put(widget with { Lifecycle = new WidgetLifecycle.Failed(error.Message) });
            registry.Log(id, error.Message);
            logger.LogWarning("Release {Id} rejected: {Message}", id, error.Message);
        }
    }

    private async Task Verify(string archive, string sha256, CancellationToken token)
    {
        if (!await verifier.Matches(archive, sha256, token)) throw new InvalidDataException("Image SHA-256 mismatch.");
    }
}
