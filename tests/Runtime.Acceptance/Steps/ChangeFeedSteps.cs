using System.Collections.Concurrent;
using MyShell.Runtime;
using Reqnroll;
using Runtime.Acceptance.Support;
using Xunit;

namespace Runtime.Acceptance.Steps;

/// <summary>RH11: registry change notifications through bounded, coalescing subscriptions.</summary>
[Binding, Scope(Tag = "RH11")]
public sealed class ChangeFeedSteps(RuntimeWorld world) : IDisposable
{
    private const string Widget = "calc";
    private RegistrySubscription? _slow, _disconnected, _reconnected;
    private Observer? _healthy, _other;

    private long Revision => world.Registry.Read().Revision;

    private async Task ReadyWidget()
    {
        await world.Publish(Widget);
        await world.Start();
        await world.Until(Widget, "ready");
    }

    private async Task ChangeAvailability(bool responsive)
    {
        var installation = await world.Installation(Widget);
        world.Containers.Find(installation.Container)!.Responsive = responsive;
        await world.Rescan();
    }

    private static async Task<long> FirstNotification(RegistrySubscription subscription)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        return await subscription.Changes.ReadAsync(timeout.Token);
    }

    // ---- slow subscriber ----

    [Given("one connected observer that is not reading notifications")]
    public async Task GivenASlowObserver()
    {
        await ReadyWidget();
        _slow = world.Registry.Subscribe();
    }

    [Given("another observer that is reading normally")]
    public void GivenAHealthyObserver() => _healthy = new Observer(world.Registry);

    [When("{int} widget availability changes occur")]
    public async Task WhenAvailabilityChanges(int changes)
    {
        for (var change = 1; change <= changes; change++)
        {
            var responsive = change % 2 == 0;
            await ChangeAvailability(responsive);
            Assert.Equal(responsive ? "ready" : "unavailable", world.Status(Widget)!.State);
        }
    }

    [Then("lifecycle work and delivery to the healthy observer continue")]
    public async Task ThenWorkAndDeliveryContinue()
    {
        Assert.Equal("ready", world.Status(Widget)!.State);
        await _healthy!.Sees(Revision);
        Assert.True(_healthy.Seen.Count > 100, $"The healthy observer received only {_healthy.Seen.Count} notifications.");
    }

    [Then("pending notification work remains within the configured capacity")]
    public void ThenPendingWorkIsBounded()
    {
        Assert.Equal(Registry.SubscriberCapacity, _slow!.Pending);
        Assert.True(_slow.Changes.TryRead(out var pending));
        Assert.Equal(Revision, pending);
    }

    [Then("the slow observer can obtain the current registry after reconnecting")]
    public async Task ThenTheSlowObserverReconnects()
    {
        _slow!.Dispose();
        _slow = world.Registry.Subscribe();
        Assert.Equal(Revision, await FirstNotification(_slow));
    }

    // ---- unchanged registry ----

    [Given("a ready widget and a live observer of registry changes")]
    public async Task GivenAReadyWidgetAndAnObserver()
    {
        await ReadyWidget();
        _slow = world.Registry.Subscribe();
        Assert.Equal(Revision, await FirstNotification(_slow));
    }

    [When("two safety rescans complete with no registry change")]
    public async Task WhenTwoRescansComplete()
    {
        await world.Rescan();
        await world.Rescan();
        Assert.Equal("ready", world.Status(Widget)!.State);
    }

    [Then("no additional registry change notification is published")]
    public void ThenNoAdditionalNotification() => Assert.False(_slow!.Changes.TryRead(out _));

    // ---- disconnect ----

    [Given("a live registry observer")]
    public async Task GivenALiveObserver()
    {
        await ReadyWidget();
        _disconnected = world.Registry.Subscribe();
        Assert.Equal(Revision, await FirstNotification(_disconnected));
        _other = new Observer(world.Registry);
        await _other.Sees(Revision);
        Assert.Equal(2, world.Registry.SubscriberCount);
    }

    [When("that observer disconnects and pending delivery is cancelled")]
    public void WhenTheObserverDisconnects() => _disconnected!.Dispose();

    [Then("its subscription and pending delivery work are released")]
    public void ThenTheSubscriptionIsReleased()
    {
        Assert.Equal(1, world.Registry.SubscriberCount);
        Assert.True(_disconnected!.Changes.Completion.IsCompleted);
        Assert.Equal(0, _disconnected.Pending);
    }

    [Then("a newly connected observer receives the current registry")]
    public async Task ThenANewObserverReceivesTheCurrentRegistry()
    {
        _reconnected = world.Registry.Subscribe();
        Assert.Equal(Revision, await FirstNotification(_reconnected));
    }

    [Then("other observers continue receiving changes")]
    public async Task ThenOtherObserversContinue()
    {
        await ChangeAvailability(responsive: false);
        Assert.Equal("unavailable", world.Status(Widget)!.State);
        await _other!.Sees(Revision);
        Assert.Equal(Revision, await FirstNotification(_reconnected!));
    }

    public void Dispose()
    {
        _slow?.Dispose();
        _disconnected?.Dispose();
        _reconnected?.Dispose();
        _healthy?.Dispose();
        _other?.Dispose();
    }
}
