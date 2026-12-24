using MyShell.WidgetContracts;

namespace MyShell.People;

public static class PeopleDefinition
{
    public static WidgetHosting Hosting { get; } = new(8092, "/health", "/widget.json");
    private static IReadOnlyList<T> ReadOnly<T>(params T[] items) => Array.AsReadOnly(items);

    /// <summary>
    /// The facts People publishes (see the People agreement's "Publishes"), which login HR linked to whom among them, and what it consumes: Organisation's reporting lines
    /// and designations, which feed the Organisation replica behind HR rights and manager visibility.
    /// </summary>
    public static WidgetEvents Events { get; } = new(
        ReadOnly("person.registered", "person.profileChanged", "person.employmentChanged", "person.departed", "person.deleted", "login.linked", "login.unlinked"),
        ReadOnly(new EventSubscription("organisation", ReadOnly("reportingLine.changed", "designation.changed"))),
        "/api/snapshot");

    public static WidgetManifest Manifest { get; } = new(2, "people", "People", "1.0.0", ReadOnly(
        new WidgetView("directory", "Directory", "/views/directory", ReadOnly(
            new WidgetCommand("refresh-directory", "Refresh directory"),
            new WidgetCommand("new-person", "New person"),
            new WidgetCommand("load-sample-people", "Load sample people", DeveloperOnly: true))),
        new WidgetView("profile", "Profile", "/views/profile", ReadOnly(
            new WidgetCommand("refresh-profile", "Refresh profile"))),
        new WidgetView("requests", "Requests", "/views/requests", ReadOnly(
            new WidgetCommand("refresh-requests", "Refresh requests"),
            new WidgetCommand("new-request", "New request")))), ReadOnly(
        new WidgetCapability("search-people", "Search people", "GET", "/api/people"),
        new WidgetCapability("manage-people", "Manage people", "POST", "/api/people"),
        new WidgetCapability("resolve-person", "Resolve a person's name", "GET", "/api/people/{personId}/name"),
        new WidgetCapability("who-am-i", "Who am I", "GET", "/api/me"),
        new WidgetCapability("request-new-person", "Request a new person", "POST", "/api/requests"),
        new WidgetCapability("read-snapshot", "Read the people snapshot", "GET", "/api/snapshot"),
        new WidgetCapability("read-facts", "Read published facts", "GET", "/api/facts")), Events);
}
