using System.Collections.Immutable;

namespace MyShell.PeopleDomain;

/// <summary>
/// Who is asking, as at a date: their login subject, the person it links to, and whether they hold HR rights,
/// either through the <c>HR</c> designation, as the installing administrator in bootstrap mode, or as the owner of a
/// personal PC, where nobody else can sign in to use them.
/// </summary>
public sealed record Access(LoginSubject? Subject, PersonId? Self, bool IsHr, bool IsBootstrapAdministrator, DateOnly Today)
{
    public bool IsLocalOwner { get; init; }

    public bool HasHrRights => IsHr || IsBootstrapAdministrator || IsLocalOwner;
}

/// <summary>Everything People holds, as one immutable value behind <see cref="PeopleDirectory"/>.</summary>
internal sealed record State(
    ImmutableDictionary<PersonId, Person> People,
    ImmutableDictionary<RequestId, RequestView> Requests,
    long LastSequence,
    ImmutableDictionary<string, PersonId> Numbers,
    EmployeeNumbering Numbering,
    OrganisationReplica Organisation,
    ImmutableDictionary<LoginSubject, SeenLogin> Logins)
{
    public static State Empty { get; } = new([], [], 0, [], EmployeeNumbering.Default, OrganisationReplica.Empty, []);
}

/// <summary>
/// People's records: an immutable value. Every change returns a new directory or a rejection;
/// nothing here touches storage, clocks or HTTP.
/// </summary>
public sealed partial class PeopleDirectory
{
    private readonly State state;

    private PeopleDirectory(State state) => this.state = state;

    public static PeopleDirectory Empty { get; } = new(State.Empty);

    private ImmutableDictionary<PersonId, Person> people => state.People;

    /// <summary>Uses <paramref name="numbering"/> for the employee numbers assigned from now on.</summary>
    public PeopleDirectory WithNumbering(EmployeeNumbering numbering) => new(state with { Numbering = numbering });

    // ---- Access (AC-3d, AC-4a) --------------------------------------------------------------

    /// <summary>
    /// Resolves who <paramref name="subject"/> is on <paramref name="today"/>. HR is whoever holds the <c>HR</c> designation;
    /// until one of them has a linked login, and so can sign in to use it, the installing <paramref name="administrator"/> has
    /// HR rights (bootstrap mode).
    /// </summary>
    public Access AccessFor(LoginSubject? subject, LoginSubject? administrator, DateOnly today)
    {
        var self = subject is { } s ? people.Values.FirstOrDefault(p => p.ActiveLogin == s)?.Id : null;
        var isHr = self is { } id && state.Organisation.Holds(id, Designation.Hr, today);
        var bootstrap = subject is not null && subject == administrator && !HrCanSignIn(today);
        return new(subject, self, isHr, bootstrap, today);
    }

    private bool HrCanSignIn(DateOnly today) => people.Values.Any(p => p.ActiveLogin is not null && state.Organisation.Holds(p.Id, Designation.Hr, today));

    // ---- People (AC-2, AC-3, AC-3a) ---------------------------------------------------------

    /// <summary>HR creates a person with one employment period; People assigns the next employee number.</summary>
    public Result<PeopleDirectory> CreatePerson(Access access, PersonId id, PersonDetails details, EmploymentType type, DateOnly start)
    {
        if (!access.HasHrRights) return Rejected(Rejection.Forbidden);
        return Register(id, details, type, start, access.Today);
    }

    /// <summary>HR changes a person's record. Employment, employee number and login link have their own commands.</summary>
    public Result<PeopleDirectory> ChangePerson(Access access, PersonId id, Revision expected, PersonDetails details) =>
        Edit(access, id, expected, p => p with { Details = details });

    /// <summary>
    /// HR corrects the period that starts on <paramref name="periodStart"/>: its type and dates. Recording an end date is how a
    /// person departs; removing it undoes the departure.
    /// </summary>
    public Result<PeopleDirectory> ChangePeriod(Access access, PersonId id, Revision expected, DateOnly periodStart, EmploymentType type, DateOnly start, DateOnly? end) =>
        Edit(access, id, expected, p => p.Periods.FirstOrDefault(x => x.Start == periodStart) is { } period
            ? p with { Periods = p.Periods.Replace(period, new EmploymentPeriod(type, start, end)) }
            : Rejection.UnknownPeriod);

    /// <summary>HR links a person to the login identity the ingress forwards, or removes the link. One login links to at most one person.</summary>
    public Result<PeopleDirectory> LinkLogin(Access access, PersonId id, Revision expected, LoginSubject? login) =>
        Edit(access, id, expected, p => p with { Login = login });

    /// <summary>HR re-hires a person whose latest period has ended: a new period on the same person, starting after that end (AC-3).</summary>
    public Result<PeopleDirectory> Rehire(Access access, PersonId id, Revision expected, EmploymentType type, DateOnly start) =>
        Edit(access, id, expected, p => p.Current.End is not { } end ? Rejection.NotEnded
            : start <= end ? Rejection.OverlappingPeriods
            : p with { Periods = p.Periods.Add(new EmploymentPeriod(type, start)) });

    /// <summary>HR changes a person's employee number to one nobody else has ever held.</summary>
    public Result<PeopleDirectory> ChangeEmployeeNumber(Access access, PersonId id, Revision expected, EmployeeNumber number)
    {
        if (state.Numbers.TryGetValue(number.Key, out var holder) && holder != id) return Rejected(Rejection.DuplicateEmployeeNumber);
        // Every number a person has held stays theirs, so it is never given to anyone else.
        var result = Edit(access, id, expected, p => p with { EmployeeNumber = number });
        return result is Result<PeopleDirectory>.Accepted { Value: var changed }
            ? Accepted(new(changed.state with { Numbers = changed.state.Numbers.SetItem(number.Key, id) }))
            : result;
    }

    /// <summary>HR soft-deletes a person entered in error: kept, hidden, and still resolvable by id (AC-3a).</summary>
    public Result<PeopleDirectory> Delete(Access access, PersonId id, Revision expected) =>
        Edit(access, id, expected, p => p with { Deleted = true });

    /// <summary>The name a reference to <paramref name="id"/> shows, for anyone, deleted people included; null when unknown.</summary>
    public PersonReference? Resolve(PersonId id) =>
        people.TryGetValue(id, out var p) ? new(p.Id, p.Details.DisplayName, p.EmployeeNumber, p.Deleted) : null;

    // ---- Writing and validation ---------------------------------------------------------------

    /// <summary>Creates a person with the next free employee number; shared by HR creation and request approval.</summary>
    private Result<PeopleDirectory> Register(PersonId id, PersonDetails details, EmploymentType type, DateOnly start, DateOnly today)
    {
        var sequence = state.LastSequence;
        EmployeeNumber number;
        do number = state.Numbering.Format(++sequence);
        while (state.Numbers.ContainsKey(number.Key));
        var person = new Person(id, Revision.Initial, number, details, [new EmploymentPeriod(type, start)], null, false);
        return Check(person, today) is { } rejection
            ? Rejected(rejection)
            : Accepted(new(state with { People = people.SetItem(id, person), LastSequence = sequence, Numbers = state.Numbers.SetItem(number.Key, id) }));
    }

    /// <summary>Applies an HR edit to a person who exists, is not deleted and is at the expected revision, then validates the result.</summary>
    private Result<PeopleDirectory> Edit(Access access, PersonId id, Revision expected, Func<Person, OneOf> edit)
    {
        if (!access.HasHrRights) return Rejected(Rejection.Forbidden);
        if (!people.TryGetValue(id, out var person)) return Rejected(Rejection.UnknownPerson);
        if (person.Deleted) return Rejected(Rejection.Deleted);
        if (person.Revision != expected) return Rejected(Rejection.StaleRevision);
        var outcome = edit(person);
        if (outcome.Rejection is { } refused) return Rejected(refused);
        var changed = outcome.Person! with { Revision = person.Revision.Next() };
        return Check(changed, access.Today) is { } rejection ? Rejected(rejection) : Accepted(new(state with { People = people.SetItem(id, changed) }));
    }

    /// <summary>Either an edited person or the reason the edit is refused.</summary>
    private readonly record struct OneOf(Person? Person, Rejection? Rejection)
    {
        public static implicit operator OneOf(Person person) => new(person, null);
        public static implicit operator OneOf(Rejection rejection) => new(null, rejection);
    }

    /// <summary>The rules every stored person meets (AC-2, AC-3, AC-7); null when <paramref name="person"/> meets them.</summary>
    private Rejection? Check(Person person, DateOnly today)
    {
        if (person.Details.DateOfBirth > today) return Rejection.FutureDateOfBirth;
        if (person.Periods.Any(p => p.End < p.Start)) return Rejection.InvalidPeriod;
        if (person.Periods.Any(p => person.Periods.Any(o => o != p && o.Overlaps(p)))) return Rejection.OverlappingPeriods;
        if (person.Periods.Any(p => p.End is null && p != person.Current)) return Rejection.OverlappingPeriods;
        var others = people.Values.Where(p => p.Id != person.Id && !p.Deleted).ToList();
        if (person.Login is { } login && others.Any(o => o.Login == login)) return Rejection.DuplicateLoginSubject;
        if (person.Details.WorkEmail is { } email && Counts(person, today)
            && others.Any(o => Counts(o, today) && o.Details.WorkEmail is { } theirs && theirs.Matches(email)))
            return Rejection.DuplicateWorkEmail;
        return null;
    }

    /// <summary>Work email uniqueness applies to people who are neither departed nor deleted.</summary>
    private static bool Counts(Person person, DateOnly today) => !person.Deleted && person.StatusOn(today) != Status.Departed;

    // ---- Helpers ------------------------------------------------------------------------------

    private static Result<PeopleDirectory> Accepted(PeopleDirectory directory) => new Result<PeopleDirectory>.Accepted(directory);
    private static Result<PeopleDirectory> Rejected(Rejection reason) => new Result<PeopleDirectory>.Rejected(reason);
}
