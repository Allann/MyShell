using System.Text.RegularExpressions;
using MyShell.Runtime;
using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using Reqnroll;
using Runtime.Acceptance.Support;
using Xunit;

namespace Runtime.Acceptance.Steps;

/// <summary>RH14: failed and interrupted installations clean up exactly their own resources, and say why.</summary>
[Binding, Scope(Tag = "RH14")]
public sealed partial class FailureCleanupSteps(RuntimeWorld world)
{
    private const string Widget = "sample", Other = "other", Unrelated = "unrelated-container";
    private string _expectedProblem = "";
    private int _effectsBefore;
    private InstallationRecord? _other, _removed;

    private IReadOnlyList<string> EffectsSince(int index) => world.Effects.Entries.Skip(index).ToList();
    private IEnumerable<Interaction> Logs => world.Registry.Read().Logs;

    [GeneratedRegex("i[0-9a-f]{16}")] private static partial Regex InstallationIdPattern();

    /// <summary>The installation id the failed attempt allocated, read from the cached archive it imported.</summary>
    private InstallationId FailedAttempt()
    {
        var load = world.Effects.Entries.Last(e => e.StartsWith("load", StringComparison.Ordinal) && e.Contains(world.CacheRoot, StringComparison.Ordinal));
        return new(InstallationIdPattern().Match(load[load.IndexOf(world.CacheRoot, StringComparison.Ordinal)..]).Value);
    }

    private static async Task Eventually(Func<bool> condition, string because)
    {
        for (var i = 0; i < 500 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition(), because);
    }

    private async Task AssertNoOwnedResources(InstallationId id)
    {
        var container = world.Allocation.Container(id);
        Assert.Null(world.Containers.Find(container));
        Assert.DoesNotContain(world.Containers.Containers, c => c.Labels.GetValueOrDefault(OwnershipLabels.Installation) == id.Value);
        Assert.False(world.Containers.HasImage(world.Allocation.OwnedImage(id)));
        Assert.False(Directory.Exists(Path.Combine(world.CacheRoot, id.Value)), "The cached release copy remains.");
        Assert.DoesNotContain(await world.Catalog.Installations(CancellationToken.None), record => record.Id == id);
    }

    // ---- failed installation ----

    [Given("another widget is ready and an unrelated container exists")]
    public async Task GivenAnotherWidgetAndAnUnrelatedContainer()
    {
        world.Containers.AddForeign(Unrelated, new Dictionary<string, string> { ["purpose"] = "someone else's" });
        await world.Publish(Other);
        await world.Start();
        await world.Until(Other, "ready");
        _other = await world.Installation(Other);
        _effectsBefore = world.Effects.Entries.Count;
    }

    [When("^a new installation fails (.+)$")]
    public async Task WhenANewInstallationFails(string stage)
    {
        var source = RuntimeWorld.ImageOf(Widget);
        switch (stage)
        {
            case "during image import":
                world.Containers.FailingImports.Add(source);
                _expectedProblem = "Podman load";
                break;
            case "after container creation":
                world.Containers.UnpublishedImages.Add(source);
                _expectedProblem = "Podman port";
                break;
            case "at the readiness deadline":
                world.Containers.UnresponsiveImages.Add(source);
                _expectedProblem = "ready within";
                break;
            case "during served manifest validation":
                world.Serve(Widget, RuntimeWorld.ManifestFor(Widget) with { Title = "Something else" });
                _expectedProblem = "Served manifest does not match approved release.";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(stage), stage, "Unknown failure stage.");
        }
        await world.Publish(Widget);
        if (stage == "at the readiness deadline") await FailAtTheDeadline();
        else await world.Rescan();
        await world.Until(Widget, "failed");
    }

    /// <summary>Readiness is polled on the runtime's clock, which only moves past the deadline when this step advances it.</summary>
    private async Task FailAtTheDeadline()
    {
        world.ActivationTime = world.Time;
        await world.Restart();
        world.BeginTick();
        await Eventually(() => world.Effects.Entries.Any(e => e.StartsWith("health ", StringComparison.Ordinal) && e.EndsWith(" failed", StringComparison.Ordinal)),
            "Readiness was never probed.");
        Assert.Equal("starting", world.Status(Widget)!.State);
        for (var waited = TimeSpan.Zero; waited <= Containers.ActivationDeadline && world.Status(Widget)!.State != "failed"; waited += TimeSpan.FromSeconds(1))
        {
            world.Time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(5);
        }
        await world.Agent!.Settle();
    }

    [Then("the failed installation has no usable contributions")]
    public void ThenTheFailedInstallationHasNoContributions()
    {
        var status = world.Status(Widget)!;
        Assert.Equal("failed", status.State);
        Assert.Null(status.Manifest);
        Assert.Null(status.Origin);
    }

    [Then("its owned partial container, image tag and unvalidated temporary copy are cleaned up")]
    public Task ThenItsOwnedPartialResourcesAreCleanedUp() => AssertNoOwnedResources(FailedAttempt());

    [Then("the failure is diagnosable")]
    public void ThenTheFailureIsDiagnosable()
    {
        Assert.Contains(_expectedProblem, world.Status(Widget)!.Error);
        Assert.Contains(Logs, log => log.Id == Widget && log.Message == "Failed installation cleanup attempted");
    }

    [Then("the other widget and unrelated container are unchanged")]
    public void ThenTheOtherWidgetAndUnrelatedContainerAreUnchanged()
    {
        Assert.Equal("ready", world.Status(Other)!.State);
        Assert.True(world.Containers.Find(_other!.Container)!.Running);
        Assert.NotNull(world.Containers.Find(Unrelated));
        Assert.DoesNotContain(EffectsSince(_effectsBefore), e => e.Contains(_other.Container, StringComparison.Ordinal) && e.StartsWith("rm", StringComparison.Ordinal));
        Assert.DoesNotContain(EffectsSince(_effectsBefore), e => e.Contains(Unrelated, StringComparison.Ordinal));
    }

    // ---- removal during activation ----

    [Given("an approved release whose container start is held in progress")]
    public async Task GivenAContainerStartIsHeld()
    {
        world.Containers.StartGate.Hold();
        world.Containers.StartsCompleteDespiteCancellation = true;
        await world.Publish(Widget);
        await world.Start();
        world.BeginTick();
        await Eventually(() => world.Containers.StartGate.InFlight == 1, "The container start was never reached.");
        _removed = await world.Installation(Widget);
    }

    [When("its entire approved release folder is deleted")]
    public async Task WhenItsFolderIsDeleted()
    {
        Directory.Delete(world.FolderOf(Widget), true);
        world.BeginTick();
        await Eventually(() => world.Status(Widget)?.State == "removing", "The deletion was not processed while the start was held.");
    }

    [When("the held container start completes")]
    public async Task WhenTheHeldStartCompletes()
    {
        world.Containers.StartGate.Release();
        await Eventually(() => world.Effects.Entries.Contains("start " + _removed!.Container), "The held start did not complete.");
        await world.Agent!.Settle();
        await world.Rescan();
    }

    [Then("installation cancellation is propagated")]
    public void ThenCancellationIsPropagated()
    {
        // The late start is never probed for readiness or treated as a failure of the release.
        Assert.DoesNotContain(world.Effects.Entries, e => e.StartsWith("health " + _removed!.Container, StringComparison.Ordinal));
        Assert.DoesNotContain(Logs, log => log.Id == Widget && log.Message == "Container started; waiting for readiness");
        Assert.Contains(world.Status(Widget)?.State, new[] { "removing", "removed" });
    }

    [Then("that attempt's owned resources are cleaned up")]
    public async Task ThenThatAttemptsResourcesAreCleanedUp()
    {
        await Eventually(() => world.Containers.Find(_removed!.Container) is null, "The late container remained.");
        await AssertNoOwnedResources(_removed!.Id);
    }

    [Then("no ready contribution or owned running container appears afterward")]
    public async Task ThenNothingAppearsAfterward()
    {
        await world.Rescan();
        await world.Rescan();
        Assert.NotEqual("ready", world.Status(Widget)?.State);
        Assert.DoesNotContain(world.Containers.Containers, c => c.Labels.ContainsKey(OwnershipLabels.Runtime));
    }

    // ---- cleanup failure ----

    [Given("a widget has been removed from its approved folder")]
    public async Task GivenAWidgetHasBeenRemoved()
    {
        world.Containers.AddForeign(Unrelated, new Dictionary<string, string>());
        await world.Publish(Widget);
        await world.Start();
        await world.Until(Widget, "ready");
        _removed = await world.Installation(Widget);
        Directory.Delete(world.FolderOf(Widget), true);
    }

    [Given("removal of its owned container fails once")]
    public void GivenRemovalFailsOnce() => world.Containers.FailingRemovals.Add(_removed!.Container);

    [When("cleanup reports its failure")]
    public async Task WhenCleanupReportsItsFailure()
    {
        await world.Rescan();
        Assert.Contains("rm failed " + _removed!.Container, world.Effects.Entries);
    }

    [Then("its contributions remain absent")]
    public void ThenItsContributionsRemainAbsent() =>
        // The shell hides a widget that is being removed; capability calls require a ready widget.
        Assert.Equal("removing", world.Status(Widget)!.State);

    [Then("developer tools show the failed cleanup and resource identity")]
    public void ThenToolsShowTheFailedCleanup()
    {
        var status = world.Status(Widget)!;
        Assert.Contains("could not be removed", status.Error);
        Assert.Equal(_removed!.Container, status.Container);
        Assert.Contains(Logs, log => log.Id == Widget && log.Message.StartsWith("Cleanup failed: ", StringComparison.Ordinal));
    }

    [When("the runtime restarts after the removal fault is cleared")]
    public async Task WhenTheRuntimeRestartsAfterTheFaultIsCleared()
    {
        Assert.Empty(world.Containers.FailingRemovals);
        Assert.NotNull(world.Containers.Find(_removed!.Container));
        await world.Restart();
        await world.Rescan();
    }

    [Then("remaining resources owned by that removed installation are cleaned up")]
    public Task ThenRemainingResourcesAreCleanedUp() => AssertNoOwnedResources(_removed!.Id);

    [Then("unrelated resources remain untouched")]
    public void ThenUnrelatedResourcesRemainUntouched()
    {
        Assert.NotNull(world.Containers.Find(Unrelated));
        Assert.DoesNotContain(world.Effects.Entries, e => e.Contains(Unrelated, StringComparison.Ordinal));
    }
}
