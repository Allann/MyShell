using MyShell.WidgetContracts;
using Xunit;

namespace Widget.Contracts.Tests;

/// <summary>Names the runtime and widgets must agree on to reach each other through the broker.</summary>
public class EventNamingTests
{
    [Fact]
    public void Events_are_published_under_the_publishers_id()
    {
        Assert.Equal("calendars.calendar.created", EventNaming.Subject("calendars", "calendar.created"));
        Assert.Equal("calendars.calendar.*", EventNaming.Subject("calendars", "calendar.*"));
        Assert.Equal("calendars.>", EventNaming.AllSubjects("calendars"));
    }

    [Fact]
    public void Each_widget_has_its_own_inbox_prefix_and_reaches_the_broker_by_its_network_alias()
    {
        Assert.Equal("_INBOX_organisation", EventNaming.InboxPrefix("organisation"));
        Assert.Equal("nats://broker:4222", EventNaming.BrokerUrl);
        Assert.Equal(("Events__Url", "Events__User", "Events__Password"), (EventNaming.UrlVariable, EventNaming.UserVariable, EventNaming.PasswordVariable));
    }

    [Fact]
    public void A_consumer_asks_the_runtime_for_a_sources_snapshot_on_a_runtime_subject_and_may_be_told_to_wait()
    {
        Assert.Equal("_MYSHELL.snapshot.calendars", EventNaming.SnapshotSubject("calendars"));
        Assert.Equal(("MyShell-Snapshot", "waiting"), (EventNaming.SnapshotStatusHeader, EventNaming.SnapshotWaiting));
    }

    [Fact]
    public void A_snapshot_request_names_the_page_wanted_and_an_empty_request_means_the_first_page()
    {
        Assert.Equal("3"u8.ToArray(), EventNaming.SnapshotRequest(3));
        Assert.Equal(3, EventNaming.SnapshotPage("3"u8.ToArray()));
        Assert.Equal(1, EventNaming.SnapshotPage([]));
        Assert.Equal(1, EventNaming.SnapshotPage("0"u8.ToArray()));
        Assert.Equal(1, EventNaming.SnapshotPage("next"u8.ToArray()));
        Assert.Throws<ArgumentOutOfRangeException>(() => EventNaming.SnapshotRequest(0));
    }
}
