using System.Collections.Immutable;

namespace MyShell.OrganisationDomain;

/// <summary>How Organisation knows a person it holds: published by People, deleted in People, or missing from People's snapshot.</summary>
public enum PersonStanding { Known, Deleted, UnknownToPeople }

/// <summary>A person's published profile as People's snapshot carries it.</summary>
public sealed record PersonCopy(PersonId Id, long Version, Name Name, DateOnly? Start, DateOnly? End, bool Deleted);

/// <summary>People slice 2: the person replica fed by People's snapshot and facts.</summary>
public sealed partial class Structure
{
    /// <summary>True once People's snapshot has been applied: the sample then adds no people of its own (S2-6).</summary>
    public bool FedByPeople => state.FedByPeople;

    /// <summary>
    /// Applies <c>person.deleted</c> (S2-4): the person is hidden from new placements; placements naming them stay for
    /// correction, and nothing is ended or published. Duplicate or older versions change nothing.
    /// </summary>
    public Structure PersonDeleted(PersonId id, long version)
    {
        if (state.People.TryGetValue(id, out var known) && known.Version >= version && known.Standing != PersonStanding.UnknownToPeople) return this;
        var person = (known ?? new PersonReplica(id, version, Name.Parse("Unknown person")!.Value, null, null)) with { Version = version, Standing = PersonStanding.Deleted };
        return new(state with { People = state.People.SetItem(id, person) });
    }

    /// <summary>
    /// Applies People's snapshot, which is authoritative (S2-5): the replica becomes exactly its profiles. A missing person
    /// still named by a placement is kept by name, unknown to People; one nobody references is dropped.
    /// </summary>
    public Structure BootstrapPeople(IEnumerable<PersonCopy> people)
    {
        var copies = people.ToImmutableDictionary(p => p.Id, p => new PersonReplica(p.Id, p.Version, p.Name, p.Start, p.End, p.Deleted ? PersonStanding.Deleted : PersonStanding.Known));
        var referenced = placements.Values.SelectMany(p => p.Versions).Select(v => v.Details.Person).ToHashSet();
        var kept = state.People.Values.Where(p => !copies.ContainsKey(p.Id) && referenced.Contains(p.Id))
            .Select(p => p with { Standing = PersonStanding.UnknownToPeople });
        return new(state with { People = copies.SetItems(kept.Select(p => KeyValuePair.Create(p.Id, p))), FedByPeople = true });
    }

    /// <summary>Whether a person can be placed from <paramref name="date"/>: known to People and active then.</summary>
    internal bool Placeable(PersonId id, DateOnly date) =>
        state.People.TryGetValue(id, out var person) && person.Standing == PersonStanding.Known && person.ActiveOn(date);
}
