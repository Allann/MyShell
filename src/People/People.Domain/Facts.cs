namespace MyShell.PeopleDomain;

/// <summary>
/// A published fact about a person: <c>person.registered</c>, <c>person.profileChanged</c>, <c>person.employmentChanged</c>,
/// <c>person.departed</c> (with the last day worked) or <c>person.deleted</c> (a tombstone). Each carries the whole published profile.
/// </summary>
public sealed record PersonFact(string Type, PublishedProfile Profile, DateOnly? LastDay = null);

public sealed partial class PeopleDirectory
{
    /// <summary>
    /// The facts a consumer needs to turn its copy of <paramref name="before"/> into this directory: at most one per changed person,
    /// each with the whole published profile, status as at <paramref name="today"/>. Changes to unpublished fields publish nothing.
    /// </summary>
    public IReadOnlyList<PersonFact> FactsSince(PeopleDirectory before, DateOnly today)
    {
        var facts = new List<PersonFact>();
        foreach (var person in people.Values.OrderBy(p => p.Id.Value))
        {
            var old = before.people.GetValueOrDefault(person.Id);
            if (old == person) continue;
            var profile = Published(person, today);
            if (old is null) facts.Add(new("person.registered", profile));
            else if (person.Deleted && !old.Deleted) facts.Add(new("person.deleted", profile));
            else if (!person.Periods.SequenceEqual(old.Periods))
                facts.Add(person.Current.Start == old.Current.Start && person.Current.End is { } lastDay && lastDay != old.Current.End
                    ? new("person.departed", profile, lastDay)
                    : new("person.employmentChanged", profile));
            else if (Comparable(profile) != Comparable(Published(old, today))) facts.Add(new("person.profileChanged", profile));
        }
        return facts;
    }

    /// <summary>The published fields a profile change compares: everything but the version and the date-dependent status.</summary>
    private static PublishedProfile Comparable(PublishedProfile profile) => profile with { Version = 0, Status = Status.Active };
}
