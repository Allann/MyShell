namespace MyShell.WidgetContracts;

/// <summary>
/// Names the runtime and widgets agree on to meet at the broker: a widget publishes under its own id, receives
/// replies under its own inbox prefix, and finds the broker and its credentials in these environment variables.
/// </summary>
public static class EventNaming
{
    /// <summary>The broker's address on the runtime's Podman network, as widget containers reach it.</summary>
    public const string BrokerUrl = "nats://broker:4222";
    public const string UrlVariable = "Events__Url";
    public const string UserVariable = "Events__User";
    public const string PasswordVariable = "Events__Password";

    /// <summary>The subject an event type (or type filter) is published on: ownership comes from the subject.</summary>
    public static string Subject(string widget, string type) => widget + "." + type;

    public static string AllSubjects(string widget) => widget + ".>";

    public static string InboxPrefix(string widget) => "_INBOX_" + widget;

    /// <summary>Where a consumer asks the runtime for a source's snapshot; the runtime relays it to the route the source declared.</summary>
    public static string SnapshotSubject(string source) => "_MYSHELL.snapshot." + source;

    /// <summary>A reply header the runtime sets, with <see cref="SnapshotWaiting"/>, while the source cannot be asked yet.</summary>
    public const string SnapshotStatusHeader = "MyShell-Snapshot";
    public const string SnapshotWaiting = "waiting";
}
