using MyShell.WidgetContracts;

namespace MyShell.Leave;

public static class LeaveDefinition
{
    public static WidgetHosting Hosting { get; } = new(8093, "/health", "/widget.json");
    private static IReadOnlyList<T> ReadOnly<T>(params T[] items) => Array.AsReadOnly(items);

    /// <summary>
    /// The facts Leave publishes (see the Leave agreement's "Publishes"). Leave follows People's people and login
    /// links, Organisation's structure, and Calendar's working days and holidays.
    /// </summary>
    public static WidgetEvents Events { get; } = new(
        ReadOnly("leave.requested", "leave.approved", "leave.declined", "leave.cancelled", "leave.balanceChanged"),
        ReadOnly(
            new EventSubscription("people", ReadOnly("person.*", "login.*")),
            new EventSubscription("organisation", ReadOnly("orgUnit.*", "position.*", "placement.*", "reportingLine.changed", "workCalendar.changed", "designation.changed")),
            new EventSubscription("calendars", ReadOnly("calendar.*"))),
        "/api/snapshot");

    public static WidgetManifest Manifest { get; } = new(2, "leave", "Leave", "1.0.0", ReadOnly(
        new WidgetView("my-leave", "My leave", "/views/my-leave", ReadOnly(
            new WidgetCommand("refresh-my-leave", "Refresh my leave"),
            new WidgetCommand("new-leave-request", "New request"),
            new WidgetCommand("load-sample-leave", "Load sample leave", DeveloperOnly: true))),
        new WidgetView("approvals", "Approvals", "/views/approvals", ReadOnly(
            new WidgetCommand("refresh-approvals", "Refresh approvals"))),
        new WidgetView("whos-away", "Who's away", "/views/whos-away", ReadOnly(
            new WidgetCommand("refresh-whos-away", "Refresh who's away"))),
        new WidgetView("administration", "Leave administration", "/views/administration", ReadOnly(
            new WidgetCommand("refresh-administration", "Refresh leave administration")))), ReadOnly(
        new WidgetCapability("my-leave", "My leave", "GET", "/api/my-leave"),
        new WidgetCapability("request-leave", "Request leave", "POST", "/api/requests"),
        new WidgetCapability("decide-leave", "Approve, decline or cancel leave", "POST", "/api/requests/{requestId}/approve"),
        new WidgetCapability("approval-queue", "Approval queue", "GET", "/api/approvals"),
        new WidgetCapability("whos-away", "Who's away", "GET", "/api/whos-away"),
        new WidgetCapability("administer-leave", "Administer leave types and balances", "PUT", "/api/leave-types/{code}"),
        new WidgetCapability("read-snapshot", "Read the leave snapshot", "GET", "/api/snapshot"),
        new WidgetCapability("read-facts", "Read published facts", "GET", "/api/facts")), Events);
}
