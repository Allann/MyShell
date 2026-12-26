using MyShell.Identity;
using System.Text.Json;
using MyShell.CalendarsDomain;
using MyShell.CalendarsInfrastructure;
using MyShell.EventDelivery;
namespace MyShell.Calendars;

/// <summary>Retiring needs only the revision the user saw.</summary>
public sealed record RetireInput(long Version);

public static class CalendarEndpoints
{
    private static readonly string[] Collections = ["jurisdictions", "holiday-definitions", "calendars", "calendar-holidays"];
    public static IServiceCollection AddCalendars(this IServiceCollection services)
    {
        static string DatabasePath(IServiceProvider provider) => provider.GetRequiredService<IConfiguration>()["CALENDARS_DATA_PATH"] ?? Path.Combine(AppContext.BaseDirectory, "artifacts", "calendars.db");
        return services
            .AddScoped<ICalendarCatalog>(provider => new SqliteCalendarCatalog(DatabasePath(provider), provider.GetService<TimeProvider>()))
            .AddHostedService<WorkingYearPublisher>()
            .AddEventDelivery(CalendarDefinition.Manifest.Id, provider => () => SqliteCalendarCatalog.Connect(DatabasePath(provider)));
    }
    public static WebApplication MapCalendars(this WebApplication app)
    {
        app.UseWidgetIdentity(CalendarDefinition.Hosting);
        app.UseDefaultFiles(); app.UseStaticFiles();
        app.MapGet("/views/{view}", (string view) => CalendarDefinition.Manifest.Views.Any(v => v.Id == view) ? Results.File(Path.Combine(app.Environment.WebRootPath!, "index.html"), "text/html") : Results.NotFound());
        app.MapGet("/widget.json", () => Results.Json(CalendarDefinition.Manifest));
        app.MapGet("/presentation/bootstrap", (IConfiguration configuration) => Results.Ok(new { shellOrigin = ValidOrigin(configuration["MYSHELL_SHELL_ORIGIN"]) }));
        app.MapGet("/health", (EventStatus events) => Results.Ok(new { events = events.State }));
        // Everyone signed in may read Calendar; platform administrators change it. Run on its own, whoever reaches it may.
        var api = app.MapGroup("").ChangesNeed(http => new(MayChange(http)), "Only a platform administrator can change Calendar.");
        api.MapGet("/api/me", (HttpContext http) => Results.Ok(new { canChange = MayChange(http) }));
        api.MapCalculations();
        api.MapGet("/api/snapshot", async (ICalendarCatalog catalog, CancellationToken cancellationToken) =>
        {
            var (snapshot, years, position, origin) = await catalog.ReadPublishedAsync(cancellationToken);
            return Results.Ok(new { origin, position, calendars = snapshot.Entries.OfType<CalendarEntry>().Select(c => new { id = c.Id.Value, name = c.Name.Value, isActive = c.IsActive, isRetired = c.IsRetired, version = c.Version.Value }), workingYears = years.Select(y => JsonSerializer.Deserialize<JsonElement>(y.Data)) });
        }).ForTheRuntimeOnly();
        api.MapPost("/api/calendars/{id:guid}/retire", async (Guid id, RetireInput input, ICalendarCatalog catalog, CancellationToken cancellationToken) =>
            CatalogId.Parse(id) is { } typed ? Map(await catalog.ChangeAsync(s => CatalogRules.Retire(s, typed, input.Version), cancellationToken)) : Problem(new("validation_failed", "Invalid identity")));
        foreach (var collection in Collections)
        {
            var captured = collection;
            api.MapGet("/api/" + collection, async (HttpRequest request, ICalendarCatalog catalog, CancellationToken cancellationToken) => List(await catalog.ReadAsync(cancellationToken), captured, request));
            api.MapGet("/api/" + collection + "/{id:guid}", async (Guid id, ICalendarCatalog catalog, CancellationToken cancellationToken) =>
            {
                var snapshot = await catalog.ReadAsync(cancellationToken); var entry = CatalogId.Parse(id) is { } typed ? snapshot.Find(captured, typed) : null;
                return entry is null ? Problem(new("not_found", "Record not found")) : Results.Ok(CatalogJson.ToDocument(entry));
            });
            api.MapPost("/api/" + collection, async (RecordData input, ICalendarCatalog catalog, CancellationToken cancellationToken) => Map(await catalog.ChangeAsync(s => CatalogRules.Save(s, captured, input), cancellationToken), true));
            api.MapPut("/api/" + collection + "/{id:guid}", async (Guid id, RecordData input, ICalendarCatalog catalog, CancellationToken cancellationToken) => CatalogId.Parse(id) is { } typed ? Map(await catalog.ChangeAsync(s => CatalogRules.Save(s, captured, input, typed), cancellationToken)) : Problem(new("validation_failed", "Invalid identity")));
            api.MapDelete("/api/" + collection + "/{id:guid}", async (Guid id, long version, ICalendarCatalog catalog, CancellationToken cancellationToken) => CatalogId.Parse(id) is { } typed ? Map(await catalog.ChangeAsync(s => CatalogRules.Delete(s, captured, typed, version), cancellationToken)) : Problem(new("validation_failed", "Invalid identity")));
        }
        return app;
    }
    private static bool MayChange(HttpContext http) => http.GetCaller() is Caller.User { IsPlatformAdministrator: true } or Caller.Standalone;
    private static string? ValidOrigin(string? value) => MyShell.WidgetContracts.PresentationOrigin.Normalize(value);
    internal static IResult Problem(CalendarError error) => Results.Problem(statusCode: error.Code switch { "not_found" => 404, "stale_revision" or "record_in_use" or "calendar_retired" => 409, "retire_instead" => 405, _ => 400 }, title: error.Message, extensions: new Dictionary<string, object?> { ["code"] = error.Code, ["errors"] = new[] { error.Message } });
    private static IResult Map(CatalogResult result, bool created = false) => result switch
    {
        CatalogSaved saved when created => Results.Created($"/api/{saved.Entry.Collection}/{saved.Entry.Id}", CatalogJson.ToDocument(saved.Entry)),
        CatalogSaved saved => Results.Ok(CatalogJson.ToDocument(saved.Entry)),
        CatalogDeleted => Results.NoContent(),
        CatalogRejected rejected => Problem(rejected.Error),
        _ => Results.StatusCode(500)
    };
    private static IResult List(CatalogSnapshot snapshot, string collection, HttpRequest request)
    {
        var query = request.Query;
        if (!TryPage(request, out var page, out var pageSize)) return Problem(new("invalid_query", "Page must be positive; pageSize must be 1..200"));
        IEnumerable<CatalogEntry> entries = snapshot.Entries.Where(e => e.Collection == collection);
        if ((query["search"].FirstOrDefault() ?? query["filter"].FirstOrDefault()) is { } search) entries = entries.Where(e => MatchesSearch(e, search));
        if (query["isActive"].FirstOrDefault() is { } active)
        {
            if (!bool.TryParse(active, out var value)) return Problem(new("invalid_query", "isActive must be true or false")); entries = entries.Where(e => e.IsActive == value);
        }
        if (collection == "calendars")
        {
            var includeRetired = false;
            if (query["includeRetired"].FirstOrDefault() is { } retired && !bool.TryParse(retired, out includeRetired)) return Problem(new("invalid_query", "includeRetired must be true or false"));
            if (!includeRetired) entries = entries.Where(e => e is not CalendarEntry { IsRetired: true });
        }
        if (collection == "holiday-definitions" && query["calculationMethod"].FirstOrDefault() is { } method) entries = entries.OfType<DefinitionEntry>().Where(d => d.Rule.Document.GetProperty("kind").GetString()!.Equals(method == "easterBased" ? "easter" : method, StringComparison.OrdinalIgnoreCase));
        var skip = (int)Math.Min(int.MaxValue, ((long)page - 1) * pageSize);
        if (collection == "calendar-holidays") return ListHolidays(entries, request, skip, page, pageSize);
        return ListEntries(entries, collection, request, skip, page, pageSize);
    }
    private static bool TryPage(HttpRequest request, out int page, out int pageSize)
    {
        var query = request.Query;
        pageSize = 50;
        return int.TryParse(query["page"].FirstOrDefault() ?? "1", out page) && page >= 1 &&
            int.TryParse(query["pageSize"].FirstOrDefault() ?? "50", out pageSize) && pageSize is >= 1 and <= 200;
    }
    private static IResult ListHolidays(IEnumerable<CatalogEntry> entries, HttpRequest request, int skip, int page, int pageSize)
    {
        var query = request.Query;
        if (query["calendarId"].FirstOrDefault() is { } calendar)
        {
            if (!Guid.TryParse(calendar, out var calendarId)) return Problem(new("invalid_query", "Invalid calendarId")); entries = entries.OfType<HolidayEntry>().Where(h => h.CalendarId.Value == calendarId);
        }
        if (query["holidayType"].FirstOrDefault() is { } type)
        {
            if (!Enum.TryParse<HolidayKind>(type, true, out var kind) || !Enum.IsDefined(kind)) return Problem(new("invalid_query", "Unknown holidayType")); entries = entries.OfType<HolidayEntry>().Where(h => h.Kind == kind);
        }
        if (query.ContainsKey("from") || query.ContainsKey("to"))
        {
            if (!CalculationEndpoints.TryRange(request, out var from, out var to)) return Problem(new("invalid_range", "Supply valid inclusive from/to date range"));
            var occurrences = entries.OfType<HolidayEntry>().SelectMany(h => h.Occurrences(from, to).Select(date => (Holiday: h, Date: date)));
            var field = SortField(request, "date"); var descending = Descending(request);
            string Key((HolidayEntry Holiday, DateOnly Date) value) => field == "date" ? value.Date.ToString("yyyy-MM-dd") : SortKey(value.Holiday, field);
            var sorted = descending ? occurrences.OrderByDescending(Key, StringComparer.OrdinalIgnoreCase) : occurrences.OrderBy(Key, StringComparer.OrdinalIgnoreCase);
            var allOccurrences = sorted.ThenBy(x => x.Holiday.Id.Value).ToArray(); return Results.Ok(new { items = allOccurrences.Skip(skip).Take(pageSize).Select(x => HolidayDocument(x.Holiday, x.Date)), total = allOccurrences.Length, page, pageSize });
        }
        return ListEntries(entries, "calendar-holidays", request, skip, page, pageSize);
    }
    private static IResult ListEntries(IEnumerable<CatalogEntry> entries, string collection, HttpRequest request, int skip, int page, int pageSize)
    {
        var sort = SortField(request, collection == "calendar-holidays" ? "date" : "name");
        var ordered = Descending(request) ? entries.OrderByDescending(e => SortKey(e, sort), StringComparer.OrdinalIgnoreCase) : entries.OrderBy(e => SortKey(e, sort), StringComparer.OrdinalIgnoreCase);
        var all = ordered.ThenBy(e => e.Id.Value).ToArray(); return Results.Ok(new { items = all.Skip(skip).Take(pageSize).Select(CatalogJson.ToDocument), total = all.Length, page, pageSize });
    }
    private static object HolidayDocument(HolidayEntry h, DateOnly date) => new { id = h.Id.Value, version = h.Version.Value, name = h.Name.Value, isActive = h.IsActive, calendarId = h.CalendarId.Value, holidayType = CatalogJson.EnumText(h.Kind), date, isRecurring = h.IsRecurring, notes = h.Notes };
    // Source management query vocabulary retained alongside the camel-case seam:
    // name/code/method/timezone/date/type/created and their _desc forms.
    private static bool MatchesSearch(CatalogEntry entry, string search) => entry.Name.Value.Contains(search, StringComparison.OrdinalIgnoreCase) || (entry switch { JurisdictionEntry j => j.Code.Value.Contains(search, StringComparison.OrdinalIgnoreCase), CalendarEntry c => c.Zone.Value.Contains(search, StringComparison.OrdinalIgnoreCase), DefinitionEntry d => d.LegislativeReference?.Contains(search, StringComparison.OrdinalIgnoreCase) == true, _ => false });
    private static string SortField(HttpRequest request, string fallback) => (request.Query["sortBy"].FirstOrDefault() ?? request.Query["order"].FirstOrDefault() ?? fallback).ToLowerInvariant().Replace("_desc", "", StringComparison.Ordinal).Replace(" desc", "", StringComparison.Ordinal);
    private static bool Descending(HttpRequest request) => request.Query["sortDirection"] == "desc" || (request.Query["order"].FirstOrDefault() ?? "").EndsWith("desc", StringComparison.OrdinalIgnoreCase);
    private static string SortKey(CatalogEntry entry, string field) => field switch
    {
        "created" => entry.Id.ToString(),
        "code" when entry is JurisdictionEntry j => j.Code.Value,
        "timezone" when entry is CalendarEntry c => c.Zone.Value,
        "method" when entry is DefinitionEntry d => d.Rule.Document.GetProperty("kind").GetString()!,
        "date" when entry is HolidayEntry h => h.Date.ToString("yyyy-MM-dd"),
        "type" when entry is HolidayEntry h => h.Kind.ToString(),
        _ => entry.Name.Value
    };
}
