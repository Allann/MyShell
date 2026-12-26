using System.Collections.Immutable;

namespace MyShell.LeaveDomain;

/// <summary>One calendar's working weekdays and holidays for a year, as Calendar publishes them.</summary>
public sealed record CalendarYear(int Year, IReadOnlyCollection<DayOfWeek> WorkingWeekdays, IReadOnlyDictionary<DateOnly, string> Holidays);

/// <summary>Calendar's snapshot as Leave needs it: every calendar it has, which of them are retired, and the published years.</summary>
public sealed record CalendarCopy(IReadOnlyList<CalendarId> Calendars, IReadOnlyList<CalendarId> Retired, IReadOnlyList<(CalendarId Calendar, CalendarYear Year)> Years);

/// <summary>
/// Leave's copy of Calendar's working days and holidays, per calendar and year (see the Leave agreement's "Consumes").
/// A retired calendar, or one Calendar no longer has, keeps the years already copied, but no new request may be counted against it.
/// </summary>
public sealed record CalendarReplica
{
    private ImmutableDictionary<(CalendarId Calendar, int Year), CalendarYear> years = ImmutableDictionary<(CalendarId, int), CalendarYear>.Empty;
    private ImmutableHashSet<CalendarId> retired = [];
    /// <summary>The calendars Calendar has; null until its snapshot has been applied.</summary>
    private ImmutableHashSet<CalendarId>? known;

    public static CalendarReplica Empty { get; } = new();

    /// <summary>Records a calendar's year, replacing any copy of the same year.</summary>
    public CalendarReplica Know(CalendarId calendar, CalendarYear year) => this with { years = years.SetItem((calendar, year.Year), year) };

    /// <summary>Records that Calendar has this calendar, though none of its working days may have arrived yet.</summary>
    public CalendarReplica Know(CalendarId calendar) => this with { known = known?.Add(calendar) };

    /// <summary>Makes the calendars, and which are retired, exactly those of Calendar's snapshot. Copied years are kept.</summary>
    public CalendarReplica HoldExactly(IEnumerable<CalendarId> calendars, IEnumerable<CalendarId> retiredCalendars) => this with { known = [.. calendars], retired = [.. retiredCalendars] };

    public CalendarReplica Retire(CalendarId calendar) => this with { retired = retired.Add(calendar) };

    /// <summary>Whether the calendar is retired or, once Calendar feeds this copy, gone from Calendar.</summary>
    public bool IsRetired(CalendarId calendar) => retired.Contains(calendar) || (known is not null && !known.Contains(calendar));

    /// <summary>Whether working days are copied for any of the years.</summary>
    public bool Covers(CalendarId calendar, int fromYear, int toYear) => years.Keys.Any(y => y.Calendar == calendar && y.Year >= fromYear && y.Year <= toYear);

    /// <summary>Every copied year, for saving.</summary>
    public IEnumerable<(CalendarId Calendar, CalendarYear Year)> Years => years.Select(y => (y.Key.Calendar, y.Value));

    public IEnumerable<CalendarId> Retired => retired;

    public IEnumerable<CalendarId>? Known => known;

    /// <summary>The dates from <paramref name="from"/> to <paramref name="to"/> inclusive that are working weekdays and not holidays.</summary>
    public Result<IReadOnlyList<DateOnly>> WorkingDays(CalendarId calendar, DateOnly from, DateOnly to)
    {
        if (to < from) return new Result<IReadOnlyList<DateOnly>>.Rejected(Rejection.InvalidRange);
        if (IsRetired(calendar)) return new Result<IReadOnlyList<DateOnly>>.Rejected(Rejection.CalendarRetired);
        var workingDates = new List<DateOnly>();
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            if (!years.TryGetValue((calendar, date.Year), out var year)) return new Result<IReadOnlyList<DateOnly>>.Rejected(Rejection.CalendarYearUnknown);
            if (IsWorked(year, date)) workingDates.Add(date);
        }
        return new Result<IReadOnlyList<DateOnly>>.Accepted(workingDates);
    }

    /// <summary>The holiday's name, "not a working day", or null when the date is worked or its year is not copied.</summary>
    public string? NotWorkedBecause(CalendarId calendar, DateOnly date) =>
        !years.TryGetValue((calendar, date.Year), out var year) ? null
        : year.Holidays.TryGetValue(date, out var holiday) ? holiday
        : year.WorkingWeekdays.Contains(date.DayOfWeek) ? null
        : "not a working day";

    private static bool IsWorked(CalendarYear year, DateOnly date) => year.WorkingWeekdays.Contains(date.DayOfWeek) && !year.Holidays.ContainsKey(date);
}
