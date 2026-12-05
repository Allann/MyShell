using System.Collections.Immutable;
using CsCheck;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using Xunit;
using static MyShell.Runtime.Domain.ReconcileAction;

namespace Runtime.Domain.Tests;

public class ReconcilerTests
{
    private static readonly WidgetManifest Manifest = new(1, "w", "W", "1", [], []);
    private static readonly Deployment Deployed = new("c", "i");
    private static readonly Serving Served = new("https://w.dev.localhost", Manifest);

    private static InstalledWidget Widget(string id, string folder, WidgetLifecycle lifecycle) => new(id, id, "1", folder, "image", lifecycle);
    private static Tracking Tracks(params (string Folder, bool Reported)[] folders) =>
        Tracking.Empty with { Tracked = folders.ToImmutableDictionary(f => f.Folder, f => new TrackedRelease(f.Reported)) };

    // ---- Examples: today's rules, one at a time ----

    [Fact]
    public void ACompleteNewReleaseIsInstalledAndTracked()
    {
        var plan = Reconciler.Plan([new("a", true, true)], Tracking.Empty, []);
        Assert.Equal([new Install("a")], plan.Actions);
        Assert.Equal(new TrackedRelease(false), plan.Next.Tracked["a"]);
    }

    [Fact]
    public void AReleaseWhoseArchiveIsMissingIsStillInstalledSoItsFailureIsReported() =>
        Assert.Equal([new Install("a")], Reconciler.Plan([new("a", true, false)], Tracking.Empty, []).Actions);

    [Fact]
    public void AFolderWithoutReleaseJsonIsStillBeingPublishedAndIsIgnored()
    {
        var plan = Reconciler.Plan([new("a", false, true)], Tracking.Empty, []);
        Assert.Empty(plan.Actions);
        Assert.Empty(plan.Next.Tracked);
    }

    [Fact]
    public void ATrackedReleaseIsNeverInstalledAgain() =>
        Assert.Empty(Reconciler.Plan([new("a", true, true)], Tracks(("a", false)), []).Actions);

    [Fact]
    public void MissingFilesInATrackedReleaseAreReportedOnceAndTheWidgetIsKept()
    {
        var first = Reconciler.Plan([new("a", true, false)], Tracks(("a", false)), []);
        Assert.Equal([new ReportPartialRelease("a")], first.Actions);
        Assert.Empty(Reconciler.Plan([new("a", false, true)], first.Next, []).Actions);
    }

    [Fact]
    public void SeveralWithdrawalsArePlannedInOrdinalFolderOrderSoPlansAreDeterministic() =>
        Assert.Equal([new Withdraw("B"), new Withdraw("a"), new Withdraw("c")],
            Reconciler.Plan([], Tracks(("c", false), ("a", false), ("B", false)), []).Actions);

    [Fact]
    public void AWithdrawnReleaseIsWithdrawnItsWidgetsMarkedAndItsCleanupAwaited()
    {
        var widgets = new[] { Widget("w", "a", new WidgetLifecycle.Ready(Deployed, Served)), Widget("x", "b", new WidgetLifecycle.Failed("e")) };
        var plan = Reconciler.Plan([new("b", true, true)], Tracks(("a", true), ("b", false)), widgets);
        Assert.Equal([new Withdraw("a"), new MarkRemoving("w"), new ProbeHealth("w")], plan.Actions);
        Assert.False(plan.Next.Tracked.ContainsKey("a"));
        Assert.Contains("a", plan.Next.RemovalsInFlight);
    }

    [Fact]
    public void AFolderRepublishedWhileItsCleanupRunsWaitsAndIsInstalledAfterwards()
    {
        var cleaning = Tracking.Empty with { RemovalsInFlight = ["a"] };
        Assert.Empty(Reconciler.Plan([new("a", true, true)], cleaning, []).Actions);
        Assert.Equal([new Install("a")], Reconciler.Plan([new("a", true, true)], cleaning.RemovalCompleted("a"), []).Actions);
    }

    [Fact]
    public void OnlyServingWidgetsAreProbed()
    {
        var widgets = new[]
        {
            Widget("r", "a", new WidgetLifecycle.Ready(Deployed, Served)), Widget("u", "a", new WidgetLifecycle.Unavailable(Deployed, Served)),
            Widget("s", "a", new WidgetLifecycle.Starting(Deployed)), Widget("f", "a", new WidgetLifecycle.Failed("e")),
        };
        Assert.Equal([new ProbeHealth("r"), new ProbeHealth("u")], Reconciler.Plan([new("a", true, true)], Tracks(("a", false)), widgets).Actions);
    }

    // ---- Properties over generated scans, tracking states and widgets ----

    private enum FolderMemory { Untracked, Tracked, TrackedReported, Cleaning }

    private sealed record World(FolderScan[] Scan, Tracking Tracking, InstalledWidget[] Widgets);

    private static readonly string[] Folders = ["f0", "f1", "f2", "f3", "f4"];
    private static readonly WidgetLifecycle[] Lifecycles =
    [
        new WidgetLifecycle.Starting(null), new WidgetLifecycle.Importing(Deployed), new WidgetLifecycle.Ready(Deployed, Served),
        new WidgetLifecycle.Unavailable(Deployed, Served), new WidgetLifecycle.Failed("e"), new WidgetLifecycle.Removing(new WidgetLifecycle.Failed("e"), null),
    ];

    private static readonly Gen<World> Worlds =
        Gen.Select(
            Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Enum<FolderMemory>()).Array[Folders.Length],
            Gen.Select(Gen.Int[0, Folders.Length - 1], Gen.Int[0, Lifecycles.Length - 1]).Array[0, 6],
            (folders, widgets) =>
            {
                var scan = Folders.Zip(folders).Where(f => f.Second.Item1).Select(f => new FolderScan(f.First, f.Second.Item2, f.Second.Item3)).ToArray();
                var tracked = Folders.Zip(folders).Where(f => f.Second.Item4 is FolderMemory.Tracked or FolderMemory.TrackedReported)
                    .ToImmutableDictionary(f => f.First, f => new TrackedRelease(f.Second.Item4 == FolderMemory.TrackedReported));
                var cleaning = Folders.Zip(folders).Where(f => f.Second.Item4 == FolderMemory.Cleaning).Select(f => f.First).ToImmutableHashSet();
                return new World(scan, new Tracking(tracked, cleaning),
                    widgets.Select((w, i) => Widget("w" + i, Folders[w.Item1], Lifecycles[w.Item2])).ToArray());
            });

    private static ReconcilePlan PlanFor(World world) => Reconciler.Plan(world.Scan, world.Tracking, world.Widgets);

    [Fact]
    public void OnlyCompleteUntrackedFoldersWithoutCleanupAreInstalled_EachExactlyOnce() => Worlds.Sample(world =>
    {
        var expected = world.Scan.Where(f => f.HasRelease && !world.Tracking.Tracked.ContainsKey(f.Folder) && !world.Tracking.RemovalsInFlight.Contains(f.Folder)).Select(f => f.Folder);
        Assert.Equal(expected.Order(), PlanFor(world).Actions.OfType<Install>().Select(a => a.Folder).Order());
    });

    [Fact]
    public void ExactlyTheTrackedFoldersThatDisappearedAreWithdrawn_AndTheirCleanupIsAwaited() => Worlds.Sample(world =>
    {
        var plan = PlanFor(world);
        var gone = world.Tracking.Tracked.Keys.Except(world.Scan.Select(f => f.Folder)).Order().ToArray();
        Assert.Equal(gone, plan.Actions.OfType<Withdraw>().Select(a => a.Folder).Order());
        Assert.All(gone, folder => Assert.False(plan.Next.Tracked.ContainsKey(folder)));
        Assert.Subset(plan.Next.RemovalsInFlight, gone.ToHashSet());
        Assert.Subset(plan.Next.RemovalsInFlight, world.Tracking.RemovalsInFlight.ToHashSet());
    });

    [Fact]
    public void ExactlyTheWidgetsOfWithdrawnFoldersAreMarkedRemoving() => Worlds.Sample(world =>
    {
        var plan = PlanFor(world);
        var withdrawn = plan.Actions.OfType<Withdraw>().Select(a => a.Folder).ToHashSet();
        Assert.Equal(world.Widgets.Where(w => withdrawn.Contains(w.ReleasePath)).Select(w => w.Id).Order(), plan.Actions.OfType<MarkRemoving>().Select(a => a.WidgetId).Order());
    });

    [Fact]
    public void PartialReleasesAreReportedOnlyWhenTrackedAndNotYetReported() => Worlds.Sample(world =>
    {
        var plan = PlanFor(world);
        var expected = world.Scan.Where(f => (!f.HasRelease || !f.HasArchive) && world.Tracking.Tracked.TryGetValue(f.Folder, out var t) && !t.PartialReported).Select(f => f.Folder);
        Assert.Equal(expected.Order(), plan.Actions.OfType<ReportPartialRelease>().Select(a => a.Folder).Order());
        Assert.All(expected, folder => Assert.True(plan.Next.Tracked[folder].PartialReported));
    });

    [Fact]
    public void ExactlyTheServingWidgetsAreProbed() => Worlds.Sample(world =>
        Assert.Equal(world.Widgets.Where(w => w.Lifecycle is WidgetLifecycle.Ready or WidgetLifecycle.Unavailable).Select(w => w.Id),
            PlanFor(world).Actions.OfType<ProbeHealth>().Select(a => a.WidgetId)));

    [Fact]
    public void ReplanningTheSameScanSettles() => Worlds.Sample(world =>
    {
        // Today's behaviour: a release installed without image.tar is reported as partial on the next scan.
        var first = PlanFor(world);
        var second = Reconciler.Plan(world.Scan, first.Next, world.Widgets);
        Assert.DoesNotContain(second.Actions, a => a is Install or Withdraw or MarkRemoving);
        var third = Reconciler.Plan(world.Scan, second.Next, world.Widgets);
        Assert.DoesNotContain(third.Actions, a => a is not ProbeHealth);
        Assert.Equal(second.Next.Tracked.OrderBy(p => p.Key), third.Next.Tracked.OrderBy(p => p.Key));
    });

    [Fact]
    public void AReleaseInstalledWithoutItsArchiveIsAlsoReportedPartialOnTheNextScan()
    {
        var first = Reconciler.Plan([new("a", true, false)], Tracking.Empty, []);
        Assert.Equal([new ReportPartialRelease("a")], Reconciler.Plan([new("a", true, false)], first.Next, []).Actions);
    }

    [Fact]
    public void AFolderIsNeverBothTrackedAndAwaitingCleanup() => Worlds.Sample(world =>
    {
        var next = PlanFor(world).Next;
        Assert.Empty(next.Tracked.Keys.Intersect(next.RemovalsInFlight));
    });

    [Fact]
    public void WithdrawalsComeBeforeInstallsAndProbesComeLast() => Worlds.Sample(world =>
    {
        var order = PlanFor(world).Actions.Select(a => a switch { Withdraw or MarkRemoving => 0, Install or ReportPartialRelease => 1, _ => 2 }).ToArray();
        Assert.Equal(order.Order(), order);
    });
}
