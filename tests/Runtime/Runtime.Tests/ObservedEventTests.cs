using MyShell.Runtime;
using MyShell.WidgetContracts;
using Xunit;

namespace Runtime.Tests;

/// <summary>Event delivery AC-14: the registry keeps the recent events and the broker state that developer tools show.</summary>
public class ObservedEventTests
{
    private static ObservedEvent Event(long sequence) =>
        new(new DateTimeOffset(2026, 12, 9, 1, 0, 0, TimeSpan.Zero).AddSeconds(sequence), "calendars", "calendar.created", sequence, Guid.CreateVersion7());

    [Fact]
    public void The_registry_keeps_the_most_recent_200_events_oldest_first_and_reports_each_as_a_change()
    {
        var registry = new Registry();
        using var subscription = registry.Subscribe();
        subscription.Changes.TryRead(out _);

        for (var sequence = 1; sequence <= 205; sequence++) registry.Observe(Event(sequence));

        var events = registry.Read().ToContract().Events;
        Assert.Equal(200, events.Count);
        Assert.Equal((6L, 205L), (events[0].Sequence, events[^1].Sequence));
        Assert.Equal(205, registry.Read().Revision);
        Assert.True(subscription.Changes.TryRead(out _));
    }

    [Fact]
    public void An_event_seen_again_after_a_resend_is_kept_once()
    {
        var registry = new Registry();
        var observed = Event(1);
        registry.Observe(observed);
        registry.Observe(observed);
        Assert.Single(registry.Read().ToContract().Events);
        Assert.Equal(1, registry.Read().Revision);
    }

    [Fact]
    public void The_broker_state_starts_as_none_and_only_a_different_state_is_a_change()
    {
        var registry = new Registry();
        Assert.Equal(BrokerProvisioning.None, registry.Read().ToContract().Broker);

        registry.SetBroker(BrokerProvisioning.Pending);
        registry.SetBroker(BrokerProvisioning.Pending);

        Assert.Equal((BrokerProvisioning.Pending, 1L), (registry.Read().ToContract().Broker, registry.Read().Revision));
    }
}
