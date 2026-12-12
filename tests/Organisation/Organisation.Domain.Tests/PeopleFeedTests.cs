using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.PlacementTests;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

/// <summary>People slice 2, S2-4 to S2-6: Organisation's person replica fed by People's snapshot and facts.</summary>
public class PeopleFeedTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    private static PersonCopy Copy(PersonId id, string name, long version = 2, DateOnly? start = null, DateOnly? end = null, bool deleted = false) =>
        new(id, version, Name.Parse(name)!.Value, start ?? Jan1, end, deleted);

    [Fact]
    public void A_deleted_person_is_hidden_from_new_placements_while_their_existing_placement_stays_for_correction()
    {
        var x = Build();
        var placement = PlacementId.New();
        var s = Accept(x.Structure.StartPlacement(placement, Placement(x.Ann, x.Staff, x.Brisbane), Jan1, null));

        var deleted = s.PersonDeleted(x.Ann, version: 2);

        Assert.Equal(PersonStanding.Deleted, deleted.Person(x.Ann)!.Standing);
        Assert.Equal("Ann", deleted.Person(x.Ann)!.Name.Value);
        Assert.Single(deleted.PlacementsAsAt(Mar1));
        Assert.Empty(deleted.FactsSince(s));
        Assert.Equal(Rejection.UnknownPerson, Reject(deleted.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Lead, x.Brisbane), Mar1, null)));
        // Whoever maintains the organisation can still end the mistaken placement.
        var view = deleted.PlacementsAsAt(Mar1).Single();
        Assert.Empty(Accept(deleted.EndPlacement(placement, view.Revision, Mar1)).PlacementsAsAt(Mar1.AddDays(1)));
    }

    [Fact]
    public void An_older_or_a_repeated_deletion_changes_nothing()
    {
        var x = Build();
        var s = x.Structure.KnowPerson(x.Ann, version: 3, Name.Parse("Ann")!.Value, Jan1, null);

        Assert.Equal(PersonStanding.Known, s.PersonDeleted(x.Ann, version: 2).Person(x.Ann)!.Standing);
        var deleted = s.PersonDeleted(x.Ann, version: 4);
        Assert.Equal(PersonStanding.Deleted, deleted.PersonDeleted(x.Ann, version: 4).Person(x.Ann)!.Standing);
    }

    [Fact]
    public void A_rehire_updates_the_dates_without_restoring_placements_ended_at_departure()
    {
        var x = Build();
        var s = Accept(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, x.Brisbane), Jan1, null));
        s = s.PersonDeparted(x.Ann, version: 2, lastDay: Mar1);
        var rehired = Mar1.AddMonths(2);

        s = s.KnowPerson(x.Ann, version: 3, Name.Parse("Ann")!.Value, start: rehired, end: null);

        Assert.Equal((rehired, (DateOnly?)null), (s.Person(x.Ann)!.Start, s.Person(x.Ann)!.End));
        Assert.Empty(s.PlacementsAsAt(rehired));
        Accept(s.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, x.Brisbane), rehired, null));
    }

    [Fact]
    public void Peoples_snapshot_is_authoritative_keeping_only_missing_people_that_placements_still_reference()
    {
        var x = Build();
        var s = Accept(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Staff, x.Brisbane), Jan1, null));
        var dee = PersonId.New();

        // Ann is renamed and Dee is new; Bob, still placed, and Cat, not placed, are missing.
        var fed = s.BootstrapPeople([Copy(x.Ann, "Ann Lee"), Copy(dee, "Dee Park", deleted: true)]);

        Assert.True(fed.FedByPeople);
        Assert.False(s.FedByPeople);
        Assert.Equal(("Ann Lee", PersonStanding.Known), (fed.Person(x.Ann)!.Name.Value, fed.Person(x.Ann)!.Standing));
        Assert.Equal(PersonStanding.Deleted, fed.Person(dee)!.Standing);
        Assert.Equal(("Bob", PersonStanding.UnknownToPeople), (fed.Person(x.Bob)!.Name.Value, fed.Person(x.Bob)!.Standing));
        Assert.Null(fed.Person(x.Cat));
        Assert.Single(fed.PlacementsAsAt(Mar1));
        Assert.Equal(Rejection.UnknownPerson, Reject(fed.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Lead, x.Brisbane), Mar1, null)));
    }

    [Fact]
    public void A_person_unknown_to_People_becomes_known_again_when_People_publishes_them()
    {
        var x = Build();
        var s = Accept(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Staff, x.Brisbane), Jan1, null)).BootstrapPeople([]);

        s = s.KnowPerson(x.Bob, version: 1, Name.Parse("Bob Roy")!.Value, Jan1, null);

        Assert.Equal(("Bob Roy", PersonStanding.Known), (s.Person(x.Bob)!.Name.Value, s.Person(x.Bob)!.Standing));
    }

    [Fact]
    public void Fed_by_People_and_each_standing_survive_storage()
    {
        var x = Build();
        var s = Accept(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Staff, x.Brisbane), Jan1, null));
        var fed = s.BootstrapPeople([Copy(x.Ann, "Ann", deleted: true)]);

        var restored = Structure.FromDocument(fed.ToDocument());

        Assert.True(restored.FedByPeople);
        Assert.Equal(PersonStanding.Deleted, restored.Person(x.Ann)!.Standing);
        Assert.Equal(PersonStanding.UnknownToPeople, restored.Person(x.Bob)!.Standing);
    }

    [Fact]
    public void Once_fed_by_People_the_sample_adds_no_people_and_skips_those_People_does_not_know()
    {
        var empty = Structure.Empty.BootstrapPeople([]);

        var none = Accept(empty.WithSampleOrganisation(Today, out var skippedAll));

        Assert.Empty(none.ToDocument().People);
        Assert.Empty(none.PlacementsAsAt(Today));
        Assert.True(skippedAll >= 25);
        Assert.Equal(11, none.UnitsAsAt(Today).Count);
    }

    [Fact]
    public void Once_fed_by_People_the_sample_places_the_sample_people_People_knows()
    {
        var standalone = Accept(Structure.Empty.WithSampleOrganisation(Today, out var skippedNone));
        // People's sample uses the same ids; give them their real names, as People's snapshot would.
        var known = standalone.ToDocument().People.Select(p => Copy(p.Id, p.Name.Value.Replace(" (sample)", ""), start: p.Start)).ToList();
        var missing = known.Single(p => p.Name.Value == "Mia Robinson");
        var fed = Structure.Empty.BootstrapPeople(known.Where(p => p != missing));

        var loaded = Accept(fed.WithSampleOrganisation(Today, out var skipped));

        Assert.Equal(0, skippedNone);
        Assert.Equal(1, skipped);
        Assert.Equal(known.Count - 1, loaded.ToDocument().People.Count);
        Assert.DoesNotContain(loaded.ToDocument().People, p => p.Name.Value.EndsWith("(sample)", StringComparison.Ordinal));
        Assert.DoesNotContain(loaded.PlacementsAsAt(Today), p => p.Details.Person == missing.Id);
        Assert.Equal(standalone.PlacementsAsAt(Today).Count(p => p.Details.Person != missing.Id), loaded.PlacementsAsAt(Today).Count);
    }
}
