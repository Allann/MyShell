using System.Text.Json;
namespace MyShell.CalendarsDomain;

/// <summary>A calendar's working weekdays and holidays for one year, as the JSON it is published with.</summary>
public sealed record WorkingYear(CatalogId Calendar, int Year, string Data);

/// <summary>
/// The years consumers count working days from: this year and the next two, for every calendar that is not retired. An
/// inactive calendar is still valid, so it is published too. A year whose holidays cannot be calculated is left out:
/// publishing it without them would count holidays as working days.
/// </summary>
public static class WorkingYears
{
    public const string FactType = "calendar.workingYearChanged";
    private const int YearsAhead = 2;

    public static IReadOnlyList<WorkingYear> Of(CatalogSnapshot snapshot, DateOnly today, CancellationToken cancellationToken = default) =>
        [.. from calendar in snapshot.Entries.OfType<CalendarEntry>()
            where !calendar.IsRetired
            from year in Enumerable.Range(today.Year, YearsAhead + 1)
            let holidays = HolidayKnowledge.CalendarRange(snapshot, calendar, new(year, 1, 1), new(year, 12, 31), cancellationToken) as GeneratedHolidays
            where holidays is not null
            select new WorkingYear(calendar.Id, year, Data(calendar, year, holidays.Items))];

    private static string Data(CalendarEntry calendar, int year, IReadOnlyList<HolidayOccurrence> occurrences) => JsonSerializer.Serialize(new
    {
        calendar = calendar.Id.Value,
        year,
        workingWeekdays = calendar.Working.Weekdays.Select(CatalogJson.EnumText),
        holidays = from occurrence in occurrences
                   from date in new[] { occurrence.ObservedDate, occurrence.CalculatedDate }.Distinct()
                   where date.Year == year && occurrence.IsDayOff(date)
                   group date == occurrence.AdditionalDate ? $"{occurrence.Name} (additional)" : occurrence.Name by date into day
                   orderby day.Key
                   select new { date = day.Key, name = string.Join(", ", day.Distinct()) },
    }, CatalogJson.Options);
}
