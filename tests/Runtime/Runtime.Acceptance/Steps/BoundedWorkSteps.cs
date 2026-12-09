using MyShell.Runtime;
using Reqnroll;
using Runtime.Acceptance.Support;
using Xunit;

namespace Runtime.Acceptance.Steps;

/// <summary>RH12: installation and health work stay bounded, and slow work never blocks other widgets.</summary>
[Binding, Scope(Tag = "RH12")]
public sealed class BoundedWorkSteps(RuntimeWorld world) : IDisposable
{
    private const string Slow = "slow", Removed = "ready", Third = "third";
    private RegistrySubscription? _observer;
    private readonly List<string> _widgets = [];
    private TimeSpan _elapsed;

    private static string Name(int index) => "w" + index.ToString("00");

    private static async Task Eventually(Func<bool> condition, Func<string> because, int milliseconds = 3000)
    {
        for (var waited = 0; waited < milliseconds && !condition(); waited += 10) await Task.Delay(10);
        Assert.True(condition(), because());
    }

    /// <summary>Advances the loop's clock in 250 ms steps, letting real work run, until the condition holds or the limit passes.</summary>
    private async Task<bool> AdvanceUntil(Func<bool> condition, TimeSpan limit)
    {
        while (!condition() && _elapsed < limit)
        {
            world.Time.Advance(TimeSpan.FromMilliseconds(250));
            _elapsed += TimeSpan.FromMilliseconds(250);
            await Task.Delay(30);
        }
        return condition();
    }

    // ---- slow activation ----

    [Given("one installation is waiting for readiness until its deadline")]
    public async Task GivenASlowInstallation()
    {
        world.Containers.UnresponsiveImages.Add("localhost/" + Slow + ":1.0.0");
        await world.Publish(Slow);
        await world.StartLoop();
        await Eventually(() => world.Effects.Entries.Any(e => e.StartsWith("health ", StringComparison.Ordinal) && e.EndsWith(" failed", StringComparison.Ordinal)),
            () => "The slow installation should be probing for readiness.");
        Assert.Equal("starting", world.Status(Slow)?.State);
    }

    [Given("another widget is ready with a connected live observer")]
    public async Task GivenAnotherReadyWidget()
    {
        await world.Publish(Removed);
        Assert.True(await AdvanceUntil(() => world.Status(Removed)?.State == "ready", TimeSpan.FromSeconds(10)), "The other widget did not become ready.");
        _observer = world.Registry.Subscribe();
        Assert.Equal("starting", world.Status(Slow)?.State);
    }

    [When("the ready widget's entire approved release folder is deleted")]
    public void WhenTheReadyWidgetsFolderIsDeleted()
    {
        _elapsed = TimeSpan.Zero;
        while (_observer!.Changes.TryRead(out _)) { }
        Directory.Delete(Path.Combine(world.Approved, Removed), true);
    }

    [When("a third complete release is published")]
    public Task WhenAThirdReleaseIsPublished() => world.Publish(Third);

    [Then("the removed widget's contributions disappear within {int} seconds")]
    public async Task ThenTheRemovedWidgetDisappears(int seconds)
    {
        Assert.True(await AdvanceUntil(() => world.Status(Removed)?.State == "removed", TimeSpan.FromSeconds(seconds)),
            $"The removed widget is {world.Status(Removed)?.State} after {_elapsed.TotalSeconds} s.");
        Assert.True(_observer!.Changes.TryRead(out var revision) && revision > 0, "The live observer was not notified.");
    }

    [Then("the third release is detected without waiting for the slow installation's deadline")]
    public async Task ThenTheThirdReleaseIsDetected()
    {
        Assert.True(await AdvanceUntil(() => world.Status(Third) is not null, TimeSpan.FromSeconds(7)), "The third release was not detected.");
        Assert.Equal("starting", world.Status(Slow)?.State);
    }

    // ---- installation bound ----

    [Given("{int} complete approved releases and an installation concurrency limit of {int}")]
    public async Task GivenReleasesAndAnInstallationLimit(int releases, int limit)
    {
        world.Limits = world.Limits with { Installations = limit };
        for (var i = 0; i < releases; i++)
        {
            await world.Publish(Name(i));
            _widgets.Add(Name(i));
        }
    }

    [Given("container activation replies are held pending")]
    public void GivenActivationRepliesAreHeld() => world.Containers.StartGate.Hold();

    [When("the runtime discovers all releases")]
    public async Task WhenTheRuntimeDiscoversAllReleases()
    {
        await world.Start();
        world.BeginTick();
    }

    [Then("at most {int} container activations are in flight together")]
    public async Task ThenAtMostActivationsAreInFlight(int limit)
    {
        await Eventually(() => world.Containers.StartGate.InFlight == limit, () => $"Expected {limit} activations in flight, saw {world.Containers.StartGate.InFlight}.");
        await Task.Delay(200);
        Assert.Equal(limit, world.Containers.StartGate.MaximumInFlight);
    }

    [When("the held replies are released")]
    [When("the held responses are released")]
    public async Task WhenTheHeldRepliesAreReleased()
    {
        world.Containers.StartGate.Release();
        world.Probe.HealthGate.Release();
        await world.Agent!.Settle();
    }

    [Then("every valid release eventually reaches readiness checks")]
    public async Task ThenEveryReleaseReachesReadinessChecks()
    {
        foreach (var widget in _widgets)
        {
            var installation = await world.Installation(widget);
            Assert.Contains($"health {installation.Container} ok", world.Effects.Entries);
            Assert.Equal("ready", world.Status(widget)?.State);
        }
        Assert.True(world.Containers.StartGate.MaximumInFlight <= world.Limits.Installations);
    }

    // ---- health bound ----

    [Given("{int} installed widgets with health responses held pending")]
    public async Task GivenInstalledWidgetsWithHealthHeld(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await world.Publish(Name(i));
            _widgets.Add(Name(i));
        }
        await world.Start();
        foreach (var widget in _widgets) await world.Until(widget, "ready");
    }

    [Given("the health concurrency limit is {int}")]
    public async Task GivenTheHealthLimit(int limit)
    {
        // The limit is fixed when the runtime starts: restart with it, then hold health replies.
        await world.Stop();
        world.Limits = world.Limits with { HealthProbes = limit };
        await world.Start();
        world.Probe.HealthGate.Hold();
    }

    [When("a health cycle begins")]
    public void WhenAHealthCycleBegins()
    {
        _probesBefore = world.Effects.Entries.Count(e => e.StartsWith("health ", StringComparison.Ordinal));
        world.BeginTick();
    }

    private int _probesBefore;

    [Then("at most {int} health probes are in flight together")]
    public async Task ThenAtMostProbesAreInFlight(int limit)
    {
        await Eventually(() => world.Probe.HealthGate.InFlight == limit, () => $"Expected {limit} health probes in flight, saw {world.Probe.HealthGate.InFlight}.");
        await Task.Delay(200);
        Assert.Equal(limit, world.Probe.HealthGate.MaximumInFlight);
    }

    [Then("every widget is eventually checked")]
    public void ThenEveryWidgetIsChecked()
    {
        var checkedNow = world.Effects.Entries.Skip(_probesBefore).Where(e => e.StartsWith("health ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(_widgets.Count, checkedNow.Select(e => e.Split(' ')[1]).Distinct().Count());
    }

    [Then("healthy widgets remain independently usable")]
    public void ThenHealthyWidgetsRemainUsable() =>
        Assert.All(_widgets, widget => Assert.Equal("ready", world.Status(widget)?.State));

    public void Dispose()
    {
        world.Containers.StartGate.Release();
        world.Probe.HealthGate.Release();
        _observer?.Dispose();
    }
}
