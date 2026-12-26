using MyShell.WidgetContracts;
namespace MyShell.Calendars;

public static class CalendarDefinition
{
    public static WidgetHosting Hosting { get; } = new(8090, "/health", "/widget.json");
    private static IReadOnlyList<T> ReadOnly<T>(params T[] items) => Array.AsReadOnly(items);
    public static WidgetManifest Manifest { get; } = new(2, "calendars", "Calendars", "1.0.0", ReadOnly(
        new WidgetView("calendars", "Calendars", "/views/calendars", ReadOnly(new WidgetCommand("refresh-calendars", "Refresh calendars"), new WidgetCommand("new-calendar", "New calendar"), new WidgetCommand("load-australian-holidays", "Load Australian holidays", DeveloperOnly: true))),
        new WidgetView("jurisdictions", "Jurisdictions", "/views/jurisdictions", ReadOnly(new WidgetCommand("refresh-jurisdictions", "Refresh jurisdictions"), new WidgetCommand("new-jurisdiction", "New jurisdiction"))),
        new WidgetView("holiday-definitions", "Holiday definitions", "/views/holiday-definitions", ReadOnly(new WidgetCommand("refresh-definitions", "Refresh definitions"), new WidgetCommand("new-definition", "New definition"), new WidgetCommand("generate-holidays", "Generate holidays"))),
        new WidgetView("calendar-holidays", "Calendar holidays", "/views/calendar-holidays", ReadOnly(new WidgetCommand("refresh-holidays", "Refresh holidays"), new WidgetCommand("new-holiday", "New holiday")))), ReadOnly(
        new WidgetCapability("manage-jurisdictions", "Manage jurisdictions", "GET", "/api/jurisdictions"), new WidgetCapability("manage-calendars", "Manage calendars", "GET", "/api/calendars"), new WidgetCapability("manage-definitions", "Manage holiday definitions", "GET", "/api/holiday-definitions"), new WidgetCapability("manage-calendar-holidays", "Manage calendar holidays", "GET", "/api/calendar-holidays"), new WidgetCapability("preview-holidays", "Preview holiday rule", "POST", "/api/holiday-definitions/preview"), new WidgetCapability("generate-calendar-holidays", "Generate observed holidays", "POST", "/api/holiday-definitions/generate")),
        new WidgetEvents(ReadOnly("calendar.created", "calendar.changed", "calendar.retired", "calendar.workingYearChanged"), ReadOnly<EventSubscription>(), "/api/snapshot"));
}
