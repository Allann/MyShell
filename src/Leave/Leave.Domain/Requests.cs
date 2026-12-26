using System.Collections.Immutable;

namespace MyShell.LeaveDomain;

public enum RequestStatus { Requested, Approved, Declined, Cancelled }

/// <summary>
/// A leave request. <paramref name="Number"/> is its business key (LR-000123). <paramref name="PartDayHours"/> is set for a
/// part-day request. <paramref name="Deduction"/> is what it takes from the balance; approval posts it to the ledger.
/// </summary>
public sealed record LeaveRequest(
    RequestId Id,
    string Number,
    PersonId Person,
    LeaveTypeCode Type,
    DateOnly From,
    DateOnly To,
    Hours? PartDayHours,
    Hours Deduction,
    RequestStatus Status,
    Revision Revision,
    string? DeclineReason = null)
{
    public bool IsOpen => Status is RequestStatus.Requested or RequestStatus.Approved;
    public bool Overlaps(DateOnly from, DateOnly to) => From <= to && from <= To;
}

public sealed partial class LeaveBook
{
    /// <summary>Hours per working day when no work arrangement says otherwise (decided 2026-12-19).</summary>
    public const decimal DefaultHoursPerDay = 7.6m;

    // ---- Calendar and Organisation replicas ---------------------------------------------------

    /// <summary>
    /// Applies Calendar's working days and holidays for one calendar and year. Open requests on that calendar touching the year
    /// are recalculated; a changed approved deduction is adjusted in the ledger (AC-8).
    /// </summary>
    public LeaveBook KnowCalendarYear(CalendarId calendar, CalendarYear year)
    {
        var book = new LeaveBook(state with { Calendars = state.Calendars.Know(calendar, year) });
        var affected = state.Requests.Values.Where(r => r.IsOpen && r.From.Year <= year.Year && r.To.Year >= year.Year
            && Timeline.At(state.WorkCalendars.GetValueOrDefault(r.Person), r.From) == calendar);
        foreach (var request in affected) book = book.Recalculate(request, request.To, "holiday change");
        return book;
    }

    /// <summary>Cancels a person's open requests after <paramref name="lastDay"/> and cuts back any spanning it.</summary>
    private LeaveBook EndLeaveAfter(PersonId person, DateOnly lastDay)
    {
        var book = this;
        foreach (var request in state.Requests.Values.Where(r => r.Person == person && r.IsOpen && r.To > lastDay))
            book = request.From > lastDay ? new(Cancelled(book.state, request)) : book.Recalculate(request, lastDay, "employment ended");
        return book;
    }

    /// <summary>
    /// Works a request's deduction out again up to <paramref name="to"/>. Days no longer worked deduct nothing. When the calendar
    /// can no longer be read (retired or missing), the deduction is kept. An approved request's change is posted as a deduction entry.
    /// </summary>
    private LeaveBook Recalculate(LeaveRequest request, DateOnly to, string because)
    {
        var deduction = Deduct(request.Person, request.From, to, request.PartDayHours) switch
        {
            Result<Hours>.Accepted(var hours) => hours,
            Result<Hours>.Rejected(Rejection.NotWorkingDay or Rejection.NoWorkingDays) => Hours.Zero,
            _ => request.Deduction,
        };
        if (deduction == request.Deduction && to == request.To) return this;
        var changed = request with { To = to, Deduction = deduction, Revision = request.Revision.Next() };
        var next = state with { Requests = state.Requests.SetItem(request.Id, changed) };
        if (request.Status == RequestStatus.Approved && deduction != request.Deduction)
            next = Append(next, request.Person, request.Type, new(LedgerEntryKind.Deduction, request.From, request.Deduction - deduction, $"{request.Number} recalculated: {because}"));
        return new(next);
    }

    /// <summary>Applies Calendar's <c>calendar.retired</c>: copied years are kept, but no new request may use the calendar.</summary>
    public LeaveBook RetireCalendar(CalendarId calendar) => new(state with { Calendars = state.Calendars.Retire(calendar) });

    /// <summary>
    /// Applies Calendar's snapshot, which is authoritative: a calendar it lacks counts as retired. Each year it holds replaces
    /// Leave's copy and recalculates open requests; years of calendars that are gone are kept, for the leave already counted.
    /// </summary>
    public LeaveBook BootstrapCalendars(CalendarCopy copy) =>
        copy.Years.Aggregate(new LeaveBook(state with { Calendars = state.Calendars.HoldExactly(copy.Calendars, copy.Retired) }), (book, y) => book.KnowCalendarYear(y.Calendar, y.Year));

    /// <summary>Applies Calendar's <c>calendar.created</c> or <c>calendar.changed</c>: the calendar exists.</summary>
    public LeaveBook KnowCalendar(CalendarId calendar) => new(state with { Calendars = state.Calendars.Know(calendar) });

    /// <summary>
    /// Why the person can request leave for no day from <paramref name="today"/> on, whatever dates they choose; null when some
    /// calendar assigned from today on has working days. The reason is that of today's calendar, or of the first one after it (S2-14).
    /// </summary>
    public Rejection? RequestsBlockedBecause(PersonId person, DateOnly today)
    {
        var timeline = state.WorkCalendars.GetValueOrDefault(person) ?? [];
        var reasons = timeline
            .Select((assigned, i) => (assigned.Value, From: Later(assigned.Effective, today), To: i + 1 < timeline.Count ? timeline[i + 1].Effective.AddDays(-1) : DateOnly.MaxValue))
            .Where(assigned => assigned.To >= assigned.From)
            .Select(assigned => NothingCountedBecause(assigned.Value, assigned.From, assigned.To)).ToList();
        return reasons.Count == 0 ? Rejection.NoWorkCalendar : reasons.Contains(null) ? null : reasons[0];
    }

    private Rejection? NothingCountedBecause(CalendarId? assigned, DateOnly from, DateOnly to) =>
        assigned is not { } calendar ? Rejection.NoWorkCalendar
        : state.Calendars.IsRetired(calendar) ? Rejection.CalendarRetired
        : state.Calendars.Covers(calendar, from.Year, to.Year) ? null
        : Rejection.CalendarYearUnknown;

    /// <summary>Applies Organisation's <c>workCalendar.changed</c>: from <paramref name="effective"/>, the person's calendar, or none.</summary>
    public LeaveBook KnowWorkCalendar(PersonId person, DateOnly effective, CalendarId? calendar) =>
        new(state with { WorkCalendars = state.WorkCalendars.SetItem(person, Timeline.Set(state.WorkCalendars.GetValueOrDefault(person), effective, calendar)) });

    /// <summary>Why <paramref name="date"/> is not a working day on the person's calendar: the holiday's name, "not a working day", or null.</summary>
    public string? NotWorkedBecause(PersonId person, DateOnly date) =>
        Timeline.At(state.WorkCalendars.GetValueOrDefault(person), date) is { } calendar ? state.Calendars.NotWorkedBecause(calendar, date) : null;

    // ---- Work arrangements --------------------------------------------------------------------

    /// <summary>An HR administrator sets a person's hours per working day from a date.</summary>
    public Result<LeaveBook> SetHoursPerDay(Access access, PersonId person, DateOnly effective, decimal hours)
    {
        if (!access.IsHrAdministrator) return Rejected(Rejection.Forbidden);
        if (!IsCurrent(person)) return Rejected(Rejection.UnknownPerson);
        if (hours is <= 0 or > 24) return Rejected(Rejection.InvalidHours);
        return Accepted(state with { HoursPerDay = state.HoursPerDay.SetItem(person, Timeline.Set(state.HoursPerDay.GetValueOrDefault(person), effective, hours)) });
    }

    public decimal HoursPerDayOn(PersonId person, DateOnly date) =>
        state.HoursPerDay.GetValueOrDefault(person)?.LastOrDefault(d => d.Effective <= date) is { } entry ? entry.Value : DefaultHoursPerDay;

    // ---- Balances seen from a request ----------------------------------------------------------

    /// <summary>
    /// The balance a request starting on <paramref name="date"/> would see: the posted balance, plus accrual not yet posted up to
    /// the day before, minus pending requests of the type (approved ones are already in the ledger).
    /// </summary>
    public Hours ProjectedBalance(PersonId person, LeaveTypeCode type, DateOnly date) =>
        Balance(person, type) + UnpostedAccrual(person, type, date.AddDays(-1)) - PendingDeductions(person, type);

    private Hours UnpostedAccrual(PersonId person, LeaveTypeCode type, DateOnly through)
    {
        if (!state.People.TryGetValue(person, out var known) || known.Deleted || TrackingStart(state, known, type) is not { } trackingStart) return Hours.Zero;
        var lastPosted = LedgerOf(person, type).Where(e => e.Kind is LedgerEntryKind.Accrual or LedgerEntryKind.Correction).Select(e => (DateOnly?)e.Date).Max();
        var from = lastPosted is { } posted ? Later(posted.AddDays(1), trackingStart) : trackingStart;
        return from > through ? Hours.Zero : Accrual.ForDays(known.Periods, PlacementsOf(state, person), state.LeaveTypes[type].Settings.AnnualRateAtFullTime, from, through);
    }

    private Hours PendingDeductions(PersonId person, LeaveTypeCode type) =>
        state.Requests.Values.Where(r => r.Person == person && r.Type == type && r.Status == RequestStatus.Requested).Aggregate(Hours.Zero, (sum, r) => sum + r.Deduction);

    // ---- Requests (AC-2, AC-4, AC-5) ----------------------------------------------------------

    public IReadOnlyList<LeaveRequest> RequestsOf(PersonId person) => state.Requests.Values.Where(r => r.Person == person).OrderBy(r => r.Number, StringComparer.Ordinal).ToList();

    public LeaveRequest? Request(RequestId id) => state.Requests.GetValueOrDefault(id);

    /// <summary>
    /// The viewer requests leave for themselves: whole working days from <paramref name="from"/> to <paramref name="to"/>, or
    /// <paramref name="partDayHours"/> on one working day. The projected balance at the start, less this deduction, must stay
    /// within the type's negative limit.
    /// </summary>
    public Result<LeaveBook> Submit(Access access, RequestId id, LeaveTypeCode type, DateOnly from, DateOnly to, Hours? partDayHours = null)
    {
        if (access.Self is not { } person) return Rejected(Rejection.NotLinked);
        if (LeaveType(type) is not { } leaveType) return Rejected(Rejection.UnknownLeaveType);
        if (!leaveType.Settings.IsActive) return Rejected(Rejection.LeaveTypeInactive);
        if (to < from) return Rejected(Rejection.InvalidRange);
        if (!IsEligible(person, from, to)) return Rejected(Rejection.NotEligible);
        var deducted = Deduct(person, from, to, partDayHours);
        if (deducted is Result<Hours>.Rejected(var deductionRefused)) return Rejected(deductionRefused);
        var deduction = ((Result<Hours>.Accepted)deducted).Value;
        if (state.Requests.Values.Any(r => r.Person == person && r.IsOpen && r.Overlaps(from, to))) return Rejected(Rejection.Overlap);
        if ((ProjectedBalance(person, type, from) - deduction).Value < -leaveType.Settings.NegativeLimit.Value) return Rejected(Rejection.ExceedsLimit);
        var number = state.LastRequestNumber + 1;
        var request = new LeaveRequest(id, $"LR-{number:000000}", person, type, from, to, partDayHours, deduction, RequestStatus.Requested, Revision.Initial);
        var submitted = state with { Requests = state.Requests.SetItem(id, request), LastRequestNumber = number };
        return Accepted(leaveType.Settings.RequiresApproval ? submitted : Approved(submitted, request));
    }

    /// <summary>Paid leave is for employees: every day of the request must fall in an employee period.</summary>
    private bool IsEligible(PersonId person, DateOnly from, DateOnly to)
    {
        if (!state.People.TryGetValue(person, out var known) || known.Deleted) return false;
        for (var date = from; date <= to; date = date.AddDays(1))
            if (!known.Periods.Any(p => p.Type == EmploymentType.Employee && p.Covers(date))) return false;
        return true;
    }

    /// <summary>What a request takes: the stated part-day hours, or each working day's hours per day, on the person's calendar.</summary>
    private Result<Hours> Deduct(PersonId person, DateOnly from, DateOnly to, Hours? partDayHours)
    {
        if (Timeline.At(state.WorkCalendars.GetValueOrDefault(person), from) is not { } calendar) return new Result<Hours>.Rejected(Rejection.NoWorkCalendar);
        var counted = state.Calendars.WorkingDays(calendar, from, to);
        if (counted is Result<IReadOnlyList<DateOnly>>.Rejected(var reason)) return new Result<Hours>.Rejected(reason);
        var workingDays = ((Result<IReadOnlyList<DateOnly>>.Accepted)counted).Value;
        if (partDayHours is { } hours)
        {
            if (from != to || hours.Value <= 0 || hours.Value >= HoursPerDayOn(person, from) || hours.Value * 4 % 1 != 0) return new Result<Hours>.Rejected(Rejection.InvalidPartDay);
            return workingDays.Count == 0 ? new Result<Hours>.Rejected(Rejection.NotWorkingDay) : new Result<Hours>.Accepted(hours);
        }
        if (workingDays.Count == 0) return new Result<Hours>.Rejected(Rejection.NoWorkingDays);
        return new Result<Hours>.Accepted(Hours.Of(workingDays.Sum(date => HoursPerDayOn(person, date))));
    }
}
