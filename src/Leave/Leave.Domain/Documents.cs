using System.Collections.Immutable;

namespace MyShell.LeaveDomain;

public sealed record LoginDocument(LoginSubject Subject, PersonId Person);
public sealed record DesignationDocument(PersonId Person, Designation Designation, DateOnly Effective, bool Held);
public sealed record PersonDocument(PersonId Id, string DisplayName, IReadOnlyList<EmploymentPeriod> Periods, long Version = 0, DateOnly? CountedFrom = null, bool Deleted = false);
public sealed record LedgerDocument(PersonId Person, LeaveTypeCode Type, IReadOnlyList<LedgerEntry> Entries);
public sealed record HolidayDocument(DateOnly Date, string Name);
public sealed record CalendarYearDocument(CalendarId Calendar, int Year, IReadOnlyList<DayOfWeek> WorkingWeekdays, IReadOnlyList<HolidayDocument> Holidays);
public sealed record WorkCalendarDocument(PersonId Person, DateOnly Effective, CalendarId? Calendar);
public sealed record HoursPerDayDocument(PersonId Person, DateOnly Effective, decimal Hours);
public sealed record ReportingLineDocument(PersonId Person, DateOnly Effective, IReadOnlyList<PersonId> Managers);

/// <summary>Everything Leave holds, in a plain form that storage adapters can persist and restore.</summary>
public sealed record LeaveDocument(
    IReadOnlyList<LeaveType> LeaveTypes,
    IReadOnlyList<LoginDocument> Logins,
    IReadOnlyList<DesignationDocument> Designations,
    IReadOnlyList<PersonDocument> People,
    IReadOnlyList<Placement> Placements,
    IReadOnlyList<LedgerDocument> Ledgers,
    IReadOnlyList<CalendarYearDocument> CalendarYears,
    IReadOnlyList<CalendarId> RetiredCalendars,
    IReadOnlyList<WorkCalendarDocument> WorkCalendars,
    IReadOnlyList<HoursPerDayDocument> HoursPerDay,
    IReadOnlyList<LeaveRequest> Requests,
    long LastRequestNumber,
    IReadOnlyList<ReportingLineDocument> ReportingLines,
    IReadOnlyList<UnitView> Units,
    bool LoginsFedByPeople = false,
    bool FedByPeople = false,
    OrganisationCopy? Organisation = null,
    IReadOnlyList<CalendarId>? KnownCalendars = null);

/// <summary>A published fact as recorded in the outbox: its stream position, when it was recorded, and its JSON payload.</summary>
public sealed record OutboxFact(long Position, string Type, DateTimeOffset Recorded, string Data);

/// <summary>Every request and balance as published, and the stream position to follow facts from.</summary>
public sealed record LeaveSnapshot(IReadOnlyList<PublishedRequest> Requests, IReadOnlyList<PublishedBalance> Balances, long Position);

public sealed partial class LeaveBook
{
    /// <summary>Everything this book holds, in a stable order so equal books give equal documents.</summary>
    public LeaveDocument ToDocument() => new(
        [.. state.LeaveTypes.Values.OrderBy(t => t.Code.Value, StringComparer.Ordinal)],
        [.. state.Logins.OrderBy(l => l.Key.Value, StringComparer.Ordinal).Select(l => new LoginDocument(l.Key, l.Value))],
        [.. state.Designations.OrderBy(d => d.Key.Person.Value).ThenBy(d => d.Key.Designation.Value, StringComparer.Ordinal)
            .SelectMany(d => d.Value.Select(v => new DesignationDocument(d.Key.Person, d.Key.Designation, v.Effective, v.Value)))],
        [.. state.People.Values.OrderBy(p => p.Id.Value).Select(p => new PersonDocument(p.Id, p.DisplayName, p.Periods, p.Version, p.CountedFrom, p.Deleted))],
        [.. state.Placements.Values.OrderBy(p => p.Id.Value)],
        [.. state.Ledgers.OrderBy(l => l.Key.Person.Value).ThenBy(l => l.Key.Type.Value, StringComparer.Ordinal).Select(l => new LedgerDocument(l.Key.Person, l.Key.Type, l.Value))],
        [.. state.Calendars.Years.OrderBy(y => y.Calendar.Value).ThenBy(y => y.Year.Year)
            .Select(y => new CalendarYearDocument(y.Calendar, y.Year.Year, [.. y.Year.WorkingWeekdays.Order()], [.. y.Year.Holidays.OrderBy(h => h.Key).Select(h => new HolidayDocument(h.Key, h.Value))]))],
        [.. state.Calendars.Retired.OrderBy(c => c.Value)],
        [.. state.WorkCalendars.OrderBy(w => w.Key.Value).SelectMany(w => w.Value.Select(v => new WorkCalendarDocument(w.Key, v.Effective, v.Value)))],
        [.. state.HoursPerDay.OrderBy(h => h.Key.Value).SelectMany(h => h.Value.Select(v => new HoursPerDayDocument(h.Key, v.Effective, v.Value)))],
        [.. state.Requests.Values.OrderBy(r => r.Number, StringComparer.Ordinal)],
        state.LastRequestNumber,
        [.. state.ReportingLines.OrderBy(l => l.Key.Value).SelectMany(l => l.Value.Select(v => new ReportingLineDocument(l.Key, v.Effective, v.Value)))],
        [.. state.Units.OrderBy(u => u.Key.Value).Select(u => new UnitView(u.Key, u.Value))],
        state.LoginsFedByPeople,
        state.FedByPeople,
        Copy(state.Organisation),
        state.Calendars.Known is { } known ? [.. known.OrderBy(c => c.Value)] : null);

    /// <summary>Restores a book saved with <see cref="ToDocument"/>. Throws <see cref="InvalidDataException"/> when the document is malformed.</summary>
    public static LeaveBook FromDocument(LeaveDocument document)
    {
        if (document.LeaveTypes.Any(t => !t.Settings.IsValid)) throw new InvalidDataException("A stored leave type is not valid.");
        var calendars = CalendarReplica.Empty;
        foreach (var year in document.CalendarYears)
            calendars = calendars.Know(year.Calendar, new(year.Year, year.WorkingWeekdays, year.Holidays.ToDictionary(h => h.Date, h => h.Name)));
        calendars = document.KnownCalendars is { } known
            ? calendars.HoldExactly(known, document.RetiredCalendars)
            : document.RetiredCalendars.Aggregate(calendars, (all, retired) => all.Retire(retired));
        var state = State.Empty with
        {
            LeaveTypes = document.LeaveTypes.ToImmutableDictionary(t => t.Code),
            Logins = document.Logins.ToImmutableDictionary(l => l.Subject, l => l.Person),
            People = document.People.ToImmutableDictionary(p => p.Id, p => new KnownPerson(p.Id, p.DisplayName, [.. p.Periods], p.Version, p.CountedFrom, p.Deleted)),
            Placements = document.Placements.ToImmutableDictionary(p => p.Id),
            Ledgers = document.Ledgers.ToImmutableDictionary(l => (l.Person, l.Type), l => l.Entries.ToImmutableList()),
            Calendars = calendars,
            Requests = document.Requests.ToImmutableDictionary(r => r.Id),
            LastRequestNumber = document.LastRequestNumber,
            Units = document.Units.ToImmutableDictionary(u => u.Id, u => u.Name),
            LoginsFedByPeople = document.LoginsFedByPeople,
            FedByPeople = document.FedByPeople,
            Organisation = document.Organisation is { } organisation ? Replica(organisation) : null,
        };
        foreach (var d in document.Designations)
            state = state with { Designations = state.Designations.SetItem((d.Person, d.Designation), Timeline.Set(state.Designations.GetValueOrDefault((d.Person, d.Designation)), d.Effective, d.Held)) };
        foreach (var w in document.WorkCalendars)
            state = state with { WorkCalendars = state.WorkCalendars.SetItem(w.Person, Timeline.Set(state.WorkCalendars.GetValueOrDefault(w.Person), w.Effective, w.Calendar)) };
        foreach (var h in document.HoursPerDay)
            state = state with { HoursPerDay = state.HoursPerDay.SetItem(h.Person, Timeline.Set(state.HoursPerDay.GetValueOrDefault(h.Person), h.Effective, h.Hours)) };
        foreach (var l in document.ReportingLines)
            state = state with { ReportingLines = state.ReportingLines.SetItem(l.Person, Timeline.Set(state.ReportingLines.GetValueOrDefault(l.Person), l.Effective, l.Managers.ToImmutableList())) };
        return new(state);
    }

    /// <summary>Every request and every balance as published, for the snapshot consumers bootstrap from.</summary>
    public (IReadOnlyList<PublishedRequest> Requests, IReadOnlyList<PublishedBalance> Balances) Published() => (
        [.. state.Requests.Values.OrderBy(r => r.Number, StringComparer.Ordinal).Select(Published)],
        [.. state.Ledgers.Keys.OrderBy(k => k.Person.Value).ThenBy(k => k.Type.Value, StringComparer.Ordinal).Select(k => new PublishedBalance(k.Person, k.Type, Balance(k.Person, k.Type)))]);
}
