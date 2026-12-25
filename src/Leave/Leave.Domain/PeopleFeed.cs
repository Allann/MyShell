using System.Collections.Immutable;

namespace MyShell.LeaveDomain;

/// <summary>A person's published profile as People's facts and snapshot carry it: their name and current employment period.</summary>
public sealed record PersonCopy(PersonId Id, long Version, string DisplayName, EmploymentPeriod Current, bool Deleted = false);

/// <summary>Leave slice 2a: the person copy fed by People's snapshot and facts.</summary>
public sealed partial class LeaveBook
{
    /// <summary>True once People's snapshot has been applied: the sample then adds no people of its own (S2-8).</summary>
    public bool FedByPeople => state.FedByPeople;

    /// <summary>
    /// Applies a <c>person.*</c> fact. Someone new is counted from <paramref name="today"/>, the day Leave learned of them (S2-4).
    /// A departure ends their leave after the last day; a deletion closes it (S2-6). Duplicate or older versions change nothing.
    /// </summary>
    public LeaveBook FollowPerson(PersonCopy person, DateOnly today)
    {
        var known = state.People.GetValueOrDefault(person.Id);
        if (known is not null && known.Version >= person.Version) return this;
        return Follow(person, known, today);
    }

    /// <summary>
    /// Applies People's snapshot, which is authoritative: Leave knows exactly its people. Someone missing from it who has leave
    /// here is kept by name and otherwise treated as deleted; anyone else missing is dropped.
    /// </summary>
    public LeaveBook BootstrapPeople(IEnumerable<PersonCopy> people, DateOnly today)
    {
        var copies = people.ToDictionary(p => p.Id);
        var book = copies.Values.Aggregate(this, (current, copy) => current.Follow(copy, state.People.GetValueOrDefault(copy.Id), today));
        foreach (var missing in state.People.Values.Where(p => !copies.ContainsKey(p.Id)))
            book = HasLeave(missing.Id) ? book.Delete(missing, today) : new(book.state with { People = book.state.People.Remove(missing.Id) });
        return new(book.state with { FedByPeople = true });
    }

    private LeaveBook Follow(PersonCopy copy, KnownPerson? known, DateOnly today)
    {
        // Leave has nothing to keep about someone it first hears of as deleted.
        if (copy.Deleted && known is null) return this;
        var person = new KnownPerson(copy.Id, copy.DisplayName, Remembering(known, copy.Current), copy.Version, CountedFrom: known is null ? today : CountedFrom(known) ?? today);
        if (copy.Deleted) return Delete(person, today);
        var book = new LeaveBook(state with { People = state.People.SetItem(copy.Id, person) });
        return copy.Current.End is { } lastDay ? book.EndLeaveAfter(copy.Id, lastDay) : book;
    }

    /// <summary>
    /// People publishes only the current period, so Leave keeps the ones that ended before it began: a re-hire adds a period (S2-5).
    /// Anything else is the same period, corrected.
    /// </summary>
    private static ImmutableList<EmploymentPeriod> Remembering(KnownPerson? known, EmploymentPeriod current) =>
        [.. (known?.Periods ?? []).Where(p => p.End < current.Start), current];

    /// <summary>Hides a person entered in error: pending leave and approved leave that hasn't finished are cancelled; the rest stays, under their name.</summary>
    private LeaveBook Delete(KnownPerson person, DateOnly today)
    {
        var next = state with { People = state.People.SetItem(person.Id, person with { Deleted = true }) };
        foreach (var request in state.Requests.Values.Where(r => r.Person == person.Id && (r.Status == RequestStatus.Requested || r.Status == RequestStatus.Approved && r.To >= today)))
            next = Cancelled(next, request);
        return new(next);
    }

    private bool HasLeave(PersonId person) => state.Ledgers.Keys.Any(k => k.Person == person) || state.Requests.Values.Any(r => r.Person == person);

    /// <summary>Whether Leave can act for the person: known, and not deleted in People.</summary>
    private bool IsCurrent(PersonId person) => state.People.TryGetValue(person, out var known) && !known.Deleted;

    /// <summary>The day counting started: when Leave learned of them, or their first day as an employee if later. Without People, that first day.</summary>
    private static DateOnly? CountedFrom(KnownPerson person)
    {
        var firstDay = person.Periods.FirstOrDefault(p => p.Type == EmploymentType.Employee)?.Start;
        return person.CountedFrom is { } learned ? Later(learned, firstDay ?? learned) : firstDay;
    }
}
