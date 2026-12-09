using MyShell.Runtime.Domain;
using MyShell.WidgetContracts;
using Xunit;

namespace Runtime.Domain.Tests;

/// <summary>What the broker must hold for the installed widgets (event delivery: Install and uninstall, AC-5, AC-6).</summary>
public class BrokerPlanTests
{
    private static WidgetManifest Manifest(string id, WidgetEvents? events, int version = 2) =>
        new(version, id, id, "1.0.0", [new WidgetView("main", id, "/", [])], [], events);

    private static readonly WidgetManifest Calendars = Manifest("calendars",
        new WidgetEvents(["calendar.created", "calendar.changed", "calendar.retired"], [], "/api/snapshot"));
    private static readonly WidgetManifest Organisation = Manifest("organisation",
        new WidgetEvents(["orgUnit.created"], [new EventSubscription("calendars", ["calendar.*"]), new EventSubscription("people", ["person.hired", "person.left"])]));
    private static readonly WidgetManifest Calculator = Manifest("calculator", null, version: 1);

    [Fact]
    public void Widgets_without_events_need_nothing_on_the_broker()
    {
        var plan = BrokerPlan.For([new BrokerMember(Calculator, "secret")]);
        Assert.True(plan.IsEmpty);
        Assert.Empty(plan.Streams);
        Assert.Empty(plan.Consumers);
    }

    [Fact]
    public void A_publisher_gets_a_stream_for_its_own_subjects_and_may_publish_only_there()
    {
        var plan = BrokerPlan.For([new BrokerMember(Calendars, "calendars-secret")]);
        var user = Assert.Single(plan.Users);
        Assert.Equal(("calendars", "calendars-secret"), (user.Name, user.Password));
        Assert.Equal(["calendars.>"], user.Publish);
        Assert.Equal(["_INBOX_calendars.>"], user.Subscribe);
        var stream = Assert.Single(plan.Streams);
        Assert.Equal("calendars", stream.Name);
        Assert.Equal(["calendars.>"], stream.Subjects);
        Assert.Empty(plan.Consumers);
    }

    [Fact]
    public void A_consumer_gets_a_durable_consumer_per_source_and_may_read_only_those_and_ask_for_their_snapshots()
    {
        var plan = BrokerPlan.For([new BrokerMember(Calendars, "a"), new BrokerMember(Organisation, "b")]);
        var organisation = plan.Users.Single(u => u.Name == "organisation");
        Assert.Equal([
            "organisation.>",
            "$JS.API.CONSUMER.INFO.calendars.organisation", "$JS.API.CONSUMER.MSG.NEXT.calendars.organisation", "$JS.ACK.calendars.organisation.>", "_MYSHELL.snapshot.calendars",
            "$JS.API.CONSUMER.INFO.people.organisation", "$JS.API.CONSUMER.MSG.NEXT.people.organisation", "$JS.ACK.people.organisation.>", "_MYSHELL.snapshot.people",
        ], organisation.Publish);
        Assert.Equal(["_INBOX_organisation.>"], organisation.Subscribe);
        Assert.Equal([
            new BrokerConsumer("calendars", "organisation", ["calendars.calendar.*"]),
            new BrokerConsumer("people", "organisation", ["people.person.hired", "people.person.left"]),
        ], plan.Consumers, BrokerConsumerComparer.Instance);
    }

    [Fact]
    public void A_consumer_of_a_widget_that_is_not_installed_still_gets_its_consumer_planned()
    {
        // The source's stream appears when it installs; the consumer is created as soon as it can be.
        var plan = BrokerPlan.For([new BrokerMember(Organisation, "b")]);
        Assert.Contains(plan.Consumers, c => c.Stream == "people");
        Assert.Equal(["organisation"], plan.Streams.Select(s => s.Name));
    }

    [Fact]
    public void A_consumer_that_publishes_nothing_may_publish_no_events()
    {
        var reader = Manifest("leave", new WidgetEvents([], [new EventSubscription("calendars", ["calendar.retired"])]));
        var user = Assert.Single(BrokerPlan.For([new BrokerMember(reader, "c")]).Users);
        Assert.DoesNotContain("leave.>", user.Publish);
        Assert.Empty(BrokerPlan.For([new BrokerMember(reader, "c")]).Streams);
    }

    [Fact]
    public void The_plan_is_ordered_by_widget_whatever_the_installation_order()
    {
        var forward = BrokerPlan.For([new BrokerMember(Calendars, "a"), new BrokerMember(Organisation, "b")]);
        var backward = BrokerPlan.For([new BrokerMember(Organisation, "b"), new BrokerMember(Calendars, "a")]);
        Assert.Equal(forward.Users.Select(u => u.Name), backward.Users.Select(u => u.Name));
        Assert.Equal(["calendars", "organisation"], forward.Users.Select(u => u.Name));
        Assert.Equal(forward.Streams.Select(s => s.Name), backward.Streams.Select(s => s.Name));
    }

    [Fact]
    public void Widget_access_names_the_network_url_and_credentials_the_widget_receives()
    {
        var access = WidgetEventAccess.For(Calendars, "calendars-secret", "myshell-local-events");
        Assert.NotNull(access);
        Assert.Equal("myshell-local-events", access.Network);
        Assert.Equal(new Dictionary<string, string>
        {
            ["Events__Url"] = "nats://broker:4222", ["Events__User"] = "calendars", ["Events__Password"] = "calendars-secret",
        }, access.Environment);
        Assert.Null(WidgetEventAccess.For(Calculator, "unused", "myshell-local-events"));
    }

    private sealed class BrokerConsumerComparer : IEqualityComparer<BrokerConsumer>
    {
        public static readonly BrokerConsumerComparer Instance = new();
        public bool Equals(BrokerConsumer? x, BrokerConsumer? y) => x is not null && y is not null && x.Stream == y.Stream && x.Name == y.Name && x.FilterSubjects.SequenceEqual(y.FilterSubjects);
        public int GetHashCode(BrokerConsumer obj) => HashCode.Combine(obj.Stream, obj.Name);
    }
}
