using System.Collections.Immutable;

namespace MyShell.LeaveDomain;

/// <summary>
/// Who is asking, as at a date: their login subject, the person it links to, and whether they are an HR administrator,
/// either through Organisation's <c>HR</c> designation, as the installing administrator in bootstrap mode, or as the owner
/// of a personal PC.
/// </summary>
public sealed record Access(LoginSubject? Subject, PersonId? Self, bool IsHrAdministrator, DateOnly Today);

/// <summary>Everything Leave holds, as one immutable value behind <see cref="LeaveBook"/>.</summary>
internal sealed record State(
    ImmutableDictionary<LeaveTypeCode, LeaveType> LeaveTypes,
    ImmutableDictionary<LoginSubject, PersonId> Logins,
    ImmutableDictionary<(PersonId Person, Designation Designation), ImmutableList<Dated<bool>>> Designations,
    ImmutableDictionary<PersonId, KnownPerson> People,
    ImmutableDictionary<PlacementId, Placement> Placements,
    ImmutableDictionary<(PersonId Person, LeaveTypeCode Type), ImmutableList<LedgerEntry>> Ledgers,
    CalendarReplica Calendars,
    ImmutableDictionary<PersonId, ImmutableList<Dated<CalendarId?>>> WorkCalendars,
    ImmutableDictionary<PersonId, ImmutableList<Dated<decimal>>> HoursPerDay,
    ImmutableDictionary<RequestId, LeaveRequest> Requests,
    long LastRequestNumber,
    ImmutableDictionary<PersonId, ImmutableList<Dated<ImmutableList<PersonId>>>> ReportingLines,
    ImmutableDictionary<UnitId, string> Units)
{
    public static State Empty { get; } = new(LeaveTypes: LeaveType.Nes.ToImmutableDictionary(t => t.Code), [], [], [], [], [], CalendarReplica.Empty, [], [], [], 0, [], []);
}

/// <summary>People's published profile as Leave needs it: the name and the employment periods.</summary>
internal sealed record KnownPerson(PersonId Id, string DisplayName, ImmutableList<EmploymentPeriod> Periods);

/// <summary>
/// Leave's records: an immutable value. Every change returns a new book or a rejection;
/// nothing here touches storage, clocks or HTTP.
/// </summary>
public sealed partial class LeaveBook
{
    private readonly State state;

    private LeaveBook(State state) => this.state = state;

    public static LeaveBook Empty { get; } = new(State.Empty);

    // ---- Access (viewer and roles, decided 2026-12-19) ----------------------------------------

    /// <summary>
    /// Resolves who <paramref name="subject"/> is on <paramref name="today"/>. HR administrators hold the <c>HR</c> designation;
    /// while nobody does, the installing <paramref name="administrator"/> is one (bootstrap mode, as in People).
    /// </summary>
    public Access AccessFor(LoginSubject? subject, LoginSubject? administrator, DateOnly today)
    {
        PersonId? self = subject is { } s && state.Logins.TryGetValue(s, out var person) ? person : null;
        var holdsHr = self is { } id && Holds(id, Designation.Hr, today);
        var bootstrap = subject is not null && subject == administrator && !AnyoneHolds(Designation.Hr, today);
        return new(subject, self, holdsHr || bootstrap, today);
    }

    /// <summary>Records that a login subject is a person (the identity-link replica; fed by the sample and fakes in slice 1).</summary>
    public LeaveBook KnowLogin(LoginSubject subject, PersonId person) => new(state with { Logins = state.Logins.SetItem(subject, person) });

    /// <summary>Applies Organisation's <c>designation.changed</c>: from <paramref name="effective"/>, whether <paramref name="person"/> holds <paramref name="designation"/>.</summary>
    public LeaveBook KnowDesignation(PersonId person, Designation designation, DateOnly effective, bool held) =>
        new(state with { Designations = state.Designations.SetItem((person, designation), Timeline.Set(state.Designations.GetValueOrDefault((person, designation)), effective, held)) });

    private bool Holds(PersonId person, Designation designation, DateOnly date) => Timeline.At(state.Designations.GetValueOrDefault((person, designation)), date);

    private bool AnyoneHolds(Designation designation, DateOnly date) => state.Designations.Any(d => d.Key.Designation == designation && Timeline.At(d.Value, date));

    private static Result<LeaveBook> Rejected(Rejection reason) => new Result<LeaveBook>.Rejected(reason);

    private static Result<LeaveBook> Accepted(State state) => new Result<LeaveBook>.Accepted(new(state));
}
