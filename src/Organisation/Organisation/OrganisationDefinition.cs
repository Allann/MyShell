using MyShell.WidgetContracts;

namespace MyShell.Organisation;

public static class OrganisationDefinition
{
    public static WidgetHosting Hosting { get; } = new(8091, "/health", "/widget.json");
    private static IReadOnlyList<T> ReadOnly<T>(params T[] items) => Array.AsReadOnly(items);

    /// <summary>The facts Organisation publishes (see the Organisation agreement's facts) and the Calendar and People events it consumes.</summary>
    public static WidgetEvents Events { get; } = new(ReadOnly(
            "orgUnit.created", "orgUnit.changed", "orgUnit.moved", "orgUnit.closed",
            "position.created", "position.changed", "position.closed",
            "location.created", "location.changed", "location.moved", "location.closed",
            "placement.started", "placement.changed", "placement.ended",
            "unitLocation.added", "unitLocation.removed",
            "reportingLine.changed", "workCalendar.changed", "designation.changed"),
        ReadOnly(new EventSubscription("calendars", ReadOnly("calendar.*")), new EventSubscription("people", ReadOnly("person.*", "login.*"))),
        "/api/snapshot");

    public static WidgetManifest Manifest { get; } = new(2, "organisation", "Organisation", "1.0.0", ReadOnly(
        new WidgetView("structure", "Structure", "/views/structure", ReadOnly(
            new WidgetCommand("refresh-structure", "Refresh structure"),
            new WidgetCommand("new-unit", "New unit"),
            new WidgetCommand("load-sample-organisation", "Load sample organisation", DeveloperOnly: true))),
        new WidgetView("unit", "Unit", "/views/unit", ReadOnly(
            new WidgetCommand("refresh-unit", "Refresh unit"),
            new WidgetCommand("new-position", "New position"),
            new WidgetCommand("new-placement", "New placement"))),
        new WidgetView("locations", "Locations", "/views/locations", ReadOnly(
            new WidgetCommand("refresh-locations", "Refresh locations"),
            new WidgetCommand("new-location", "New location"))),
        new WidgetView("reporting-line", "Reporting line", "/views/reporting-line", ReadOnly(
            new WidgetCommand("refresh-reporting-line", "Refresh reporting line")))), ReadOnly(
        new WidgetCapability("manage-units", "Manage organisation units", "GET", "/api/units"),
        new WidgetCapability("manage-positions", "Manage positions", "GET", "/api/positions"),
        new WidgetCapability("manage-locations", "Manage locations", "GET", "/api/locations"),
        new WidgetCapability("manage-unit-locations", "Manage unit locations", "GET", "/api/unit-locations"),
        new WidgetCapability("manage-placements", "Manage placements", "GET", "/api/placements"),
        new WidgetCapability("resolve-reporting-line", "Resolve a reporting line", "GET", "/api/people/{personId}/reporting-line"),
        new WidgetCapability("read-snapshot", "Read the organisation snapshot", "GET", "/api/snapshot"),
        new WidgetCapability("read-facts", "Read published facts", "GET", "/api/facts")), Events);
}
