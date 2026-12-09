using Reqnroll;
using Runtime.Acceptance.Support;
using Xunit;

namespace Runtime.Acceptance.Steps;

/// <summary>RH10: a lost folder notification is recovered by the timed safety rescan.</summary>
[Binding, Scope(Tag = "RH10")]
public sealed class SafetyRescanSteps(RuntimeWorld world)
{
    private const string Widget = "calc";
    private int _ticks;

    [Given("the runtime is observing an empty approved install folder")]
    public async Task GivenTheRuntimeIsObservingAnEmptyFolder()
    {
        Directory.CreateDirectory(world.Approved);
        await world.StartLoop();
        _ticks = world.Loop!.Ticks;
        Assert.Empty(world.Registry.Read().Widgets);
    }

    [When("a complete release is published without a folder notification being delivered")]
    public async Task WhenAReleaseIsPublishedWithoutNotification()
    {
        world.Source.Deliver = false;
        await world.Publish(Widget);
        // The real watcher did notice the change; the gate withheld it.
        for (var i = 0; i < 200 && world.Source.Dropped == 0; i++) await Task.Delay(10);
        Assert.True(world.Source.Dropped > 0, "The folder watcher raised no notification to withhold.");
        await Task.Delay(300);
        Assert.Equal(_ticks, world.Loop!.Ticks);
        Assert.Null(world.Status(Widget));
    }

    [Then("the next {int} second safety rescan detects that release")]
    public async Task ThenTheNextSafetyRescanDetectsIt(int seconds)
    {
        world.Time.Advance(TimeSpan.FromSeconds(seconds) - TimeSpan.FromMilliseconds(100));
        await Task.Delay(300);
        Assert.Equal(_ticks, world.Loop!.Ticks);
        Assert.Null(world.Status(Widget));
        world.Time.Advance(TimeSpan.FromMilliseconds(100));
        await world.UntilTicks(_ticks + 1);
        Assert.NotNull(world.Status(Widget));
    }

    [Then("installation proceeds without manual intervention")]
    public async Task ThenInstallationProceeds()
    {
        for (var i = 0; i < 300 && world.Status(Widget)?.State != "ready"; i++) await Task.Delay(10);
        Assert.Equal("ready", world.Status(Widget)?.State);
    }
}
