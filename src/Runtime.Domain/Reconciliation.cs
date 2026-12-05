using System.Collections.Immutable;

namespace MyShell.Runtime.Domain;

/// <summary>One folder found in the approved-releases folder. A release is complete once release.json is published.</summary>
public sealed record FolderScan(string Folder, bool HasRelease, bool HasArchive);

/// <summary>What the runtime remembers between scans: folders it is tracking, and folders whose cleanup is still running.</summary>
public sealed record Tracking(ImmutableDictionary<string, TrackedRelease> Tracked, ImmutableHashSet<string> RemovalsInFlight)
{
    public static Tracking Empty { get; } = new(ImmutableDictionary<string, TrackedRelease>.Empty, ImmutableHashSet<string>.Empty);
    /// <summary>Cleanup for a withdrawn folder finished; a release published there again can be installed.</summary>
    public Tracking RemovalCompleted(string folder) => this with { RemovalsInFlight = RemovalsInFlight.Remove(folder) };
}

/// <summary>A tracked release folder. <see cref="PartialReported"/> records that missing files were already reported.</summary>
public sealed record TrackedRelease(bool PartialReported);

public abstract record ReconcileAction
{
    private ReconcileAction() { }
    /// <summary>Verify, import and start the release in this folder.</summary>
    public sealed record Install(string Folder) : ReconcileAction;
    /// <summary>The release folder disappeared: stop its installation and clean up once it settles.</summary>
    public sealed record Withdraw(string Folder) : ReconcileAction;
    public sealed record MarkRemoving(string WidgetId) : ReconcileAction;
    /// <summary>A tracked release lost release.json or image.tar; its running widget is kept.</summary>
    public sealed record ReportPartialRelease(string Folder) : ReconcileAction;
    public sealed record ProbeHealth(string WidgetId) : ReconcileAction;
}

public sealed record ReconcilePlan(IReadOnlyList<ReconcileAction> Actions, Tracking Next);

/// <summary>Pure reconciliation of the approved-releases folder against what the runtime is tracking.</summary>
public static class Reconciler
{
    /// <summary>
    /// Withdrawals first, then new and partial releases in scan order, then health probes.
    /// Releases are never reinstalled while tracked, and a folder waits while its cleanup runs.
    /// </summary>
    public static ReconcilePlan Plan(IReadOnlyList<FolderScan> scan, Tracking tracking, IReadOnlyList<InstalledWidget> widgets)
    {
        var actions = new List<ReconcileAction>();
        var present = scan.Select(folder => folder.Folder).ToHashSet(StringComparer.Ordinal);
        var tracked = tracking.Tracked;
        var cleaning = tracking.RemovalsInFlight;

        foreach (var withdrawn in tracking.Tracked.Keys.Where(folder => !present.Contains(folder)).Order(StringComparer.Ordinal))
        {
            actions.Add(new ReconcileAction.Withdraw(withdrawn));
            actions.AddRange(widgets.Where(widget => widget.ReleasePath == withdrawn).Select(widget => new ReconcileAction.MarkRemoving(widget.Id)));
            tracked = tracked.Remove(withdrawn);
            cleaning = cleaning.Add(withdrawn);
        }

        foreach (var folder in scan.Where(folder => !cleaning.Contains(folder.Folder)))
        {
            if (tracked.TryGetValue(folder.Folder, out var release))
            {
                if ((folder.HasRelease && folder.HasArchive) || release.PartialReported) continue;
                actions.Add(new ReconcileAction.ReportPartialRelease(folder.Folder));
                tracked = tracked.SetItem(folder.Folder, release with { PartialReported = true });
            }
            else if (folder.HasRelease)
            {
                actions.Add(new ReconcileAction.Install(folder.Folder));
                tracked = tracked.Add(folder.Folder, new TrackedRelease(PartialReported: false));
            }
        }

        actions.AddRange(widgets.Where(widget => widget.Lifecycle is WidgetLifecycle.Ready or WidgetLifecycle.Unavailable)
            .Select(widget => new ReconcileAction.ProbeHealth(widget.Id)));
        return new(actions, new Tracking(tracked, cleaning));
    }
}
