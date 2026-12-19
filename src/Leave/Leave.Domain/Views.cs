namespace MyShell.LeaveDomain;

/// <summary>One leave type's balance, the balance a request starting today would see, and the ledger behind it.</summary>
public sealed record BalanceLine(LeaveTypeCode Type, Name TypeName, Hours Balance, Hours Projected, IReadOnlyList<LedgerEntry> Ledger);

/// <summary>A person's balances and requests, as "My leave" and HR's view of a person show them.</summary>
public sealed record PersonLeave(PersonId Person, string DisplayName, IReadOnlyList<BalanceLine> Balances, IReadOnlyList<LeaveRequest> Requests);

/// <summary>An open request in the "Who's away" range, for someone placed in the unit.</summary>
public sealed record AwayEntry(PersonId Person, string DisplayName, LeaveRequest Request);

public sealed record UnitView(UnitId Id, string Name);

public sealed record PersonSummary(PersonId Id, string DisplayName);

public sealed partial class LeaveBook
{
    /// <summary>Applies an Organisation unit fact: the unit's name, for the "Who's away" picker.</summary>
    public LeaveBook KnowUnit(UnitId unit, string name) => new(state with { Units = state.Units.SetItem(unit, name) });

    public IReadOnlyList<UnitView> Units => state.Units.Select(u => new UnitView(u.Key, u.Value)).OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>A person's name as People publishes it, or null when People has not told Leave about them.</summary>
    public string? DisplayNameOf(PersonId person) => state.People.TryGetValue(person, out var known) ? known.DisplayName : null;

    /// <summary>For HR administrators: everyone Leave knows, by name, to pick whose leave to administer.</summary>
    public Result<IReadOnlyList<PersonSummary>> People(Access access) =>
        access.IsHrAdministrator
            ? new Result<IReadOnlyList<PersonSummary>>.Accepted(state.People.Values.Select(p => new PersonSummary(p.Id, p.DisplayName)).OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList())
            : new Result<IReadOnlyList<PersonSummary>>.Rejected(Rejection.Forbidden);

    /// <summary>The viewer's own leave (AC-9). A login with no linked person is rejected as <see cref="Rejection.NotLinked"/>.</summary>
    public Result<PersonLeave> MyLeave(Access access) =>
        access.Self is { } self ? LeaveOf(access, self) : new Result<PersonLeave>.Rejected(Rejection.NotLinked);

    /// <summary>A person's leave, for the person themselves or an HR administrator.</summary>
    public Result<PersonLeave> LeaveOf(Access access, PersonId person)
    {
        if (access.Self != person && !access.IsHrAdministrator) return new Result<PersonLeave>.Rejected(Rejection.Forbidden);
        if (!state.People.TryGetValue(person, out var known)) return new Result<PersonLeave>.Rejected(Rejection.UnknownPerson);
        var balances = LeaveTypes.Select(t => new BalanceLine(t.Code, t.Settings.Name, Balance(person, t.Code), ProjectedBalance(person, t.Code, access.Today), Ledger(person, t.Code))).ToList();
        return new Result<PersonLeave>.Accepted(new(person, known.DisplayName, balances, RequestsOf(person)));
    }

    /// <summary>Approved and pending leave from <paramref name="from"/> to <paramref name="to"/> for people placed in the unit, substantive or acting.</summary>
    public IReadOnlyList<AwayEntry> WhosAway(UnitId unit, DateOnly from, DateOnly to)
    {
        var members = state.Placements.Values.Where(p => p.Unit == unit && p.Start <= to && (p.End is not { } end || end >= from)).Select(p => p.Person).ToHashSet();
        return state.Requests.Values
            .Where(r => members.Contains(r.Person) && r.IsOpen && r.Overlaps(from, to))
            .Select(r => new AwayEntry(r.Person, state.People.TryGetValue(r.Person, out var known) ? known.DisplayName : "(unknown to People)", r))
            .OrderBy(a => a.Request.From).ThenBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
