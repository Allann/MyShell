using System.Text.Json;
using MyShell.Identity;
using MyShell.CalendarsDomain;
namespace MyShell.Calendars;

public sealed record PreviewRequest(string? Name, JsonElement Rule, int[]? Years, string? SubstituteRule);
public sealed record GenerateRequest(Guid JurisdictionId, int Year, Guid? DefinitionId);
public static class CalculationEndpoints
{
    public static void MapCalculations(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/holiday-definitions/preview", (PreviewRequest request) =>
        {
            var rule = HolidayRule.Parse(request.Rule);
            if (rule is null) return CalendarEndpoints.Problem(new("invalid_rule", "Invalid holiday rule or date; supply supported calculation parameters"));
            if (!Enum.TryParse<Substitution>(request.SubstituteRule ?? "noSubstitute", true, out var substitution) || !Enum.IsDefined(substitution)) return CalendarEndpoints.Problem(new("invalid_substitution", "Unknown substitution rule"));
            return Map(HolidayKnowledge.Preview(rule, request.Years ?? [], substitution));
        }).ChangesNothing();
        app.MapPost("/api/holiday-definitions/generate", async (GenerateRequest request, ICalendarCatalog catalog, CancellationToken cancellationToken) =>
        {
            var id = CatalogId.Parse(request.JurisdictionId); var definition = request.DefinitionId is { } raw ? CatalogId.Parse(raw) : null;
            if (id is null || request.DefinitionId is not null && definition is null) return CalendarEndpoints.Problem(new("validation_failed", "Invalid identity"));
            var snapshot = await catalog.ReadAsync(cancellationToken);
            return Map(HolidayKnowledge.Generate(snapshot, id.Value, request.Year, definition));
        }).ChangesNothing();
        // Developer sample data (AC-22); declared to the shell as a developer-only command.
        app.MapPost("/api/samples/australian-holidays", async (ICalendarCatalog catalog, CancellationToken cancellationToken) =>
            await catalog.ChangeAsync(AustralianHolidays.Load, cancellationToken) switch
            {
                CatalogLoaded loaded => Results.Ok(new { created = loaded.Created }),
                CatalogRejected rejected => CalendarEndpoints.Problem(rejected.Error),
                _ => Results.StatusCode(500)
            });
        app.MapGet("/api/calendars/{id:guid}/dates", async (Guid id, HttpRequest request, ICalendarCatalog catalog, CancellationToken cancellationToken) =>
        {
            if (!TryRange(request, out var from, out var to)) return CalendarEndpoints.Problem(new("invalid_range", "Supply inclusive YYYY-MM-DD from/to (at most 10 years)"));
            var snapshot = await catalog.ReadAsync(cancellationToken); var calendar = snapshot.Entries.OfType<CalendarEntry>().FirstOrDefault(c => c.Id.Value == id);
            if (calendar is null) return CalendarEndpoints.Problem(new("not_found", "Calendar not found"));
            var range = HolidayKnowledge.CalendarRange(snapshot, calendar, from, to, cancellationToken);
            if (range is GenerationFailed failed) return CalendarEndpoints.Problem(failed.Error);
            var complete = (GeneratedHolidays)range;
            var items = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(offset =>
            {
                var date = from.AddDays(offset); var holidays = complete.Items.Where(i => i.ObservedDate == date || i.CalculatedDate == date).ToArray();
                // Holidays of descendant jurisdictions are shown but do not decide this calendar's working days.
                return new { date, isWorkingDay = calendar.IsActive && calendar.Working.Includes(date) && !holidays.Any(i => i.Source != "subdivision" && i.HeldOn(date) && i.HolidayType != "optionalHoliday"), workingDayStart = calendar.Working.Start, workingDayEnd = calendar.Working.End, holidays };
            });
            return Results.Ok(new { calendar = CatalogJson.ToDocument(calendar), items, conflicts = complete.Conflicts });
        });
    }
    internal static bool TryRange(HttpRequest request, out DateOnly from, out DateOnly to)
    {
        from = default; to = default;
        return DateOnly.TryParseExact(request.Query["from"], "yyyy-MM-dd", out from) && DateOnly.TryParseExact(request.Query["to"], "yyyy-MM-dd", out to) && from <= to && to.DayNumber - from.DayNumber <= 3660;
    }
    private static IResult Map(GenerationResult result) => result switch { GeneratedHolidays generated => Results.Ok(new { items = generated.Items, conflicts = generated.Conflicts }), GenerationFailed failed => CalendarEndpoints.Problem(failed.Error), _ => Results.StatusCode(500) };
}
