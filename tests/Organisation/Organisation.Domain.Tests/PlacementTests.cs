using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.LocationTests;
using static Organisation.Domain.Tests.PositionTests;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

public class PlacementTests
{
    internal sealed record Org(Structure Structure, UnitId Ops, PositionId Lead, PositionId Staff, LocationId Brisbane, LocationId Paris, PersonId Ann, PersonId Bob, PersonId Cat);

    internal static Org Build()
    {
        var (ops, lead, staff, brisbane, paris) = (UnitId.New(), PositionId.New(), PositionId.New(), LocationId.New(), LocationId.New());
        var (ann, bob, cat) = (PersonId.New(), PersonId.New(), PersonId.New());
        var s = Accept(Structure.Empty.CreateUnit(ops, Unit("OPS"), Jan1));
        s = Accept(s.CreatePosition(lead, Position("LEAD", ops, head: true), Jan1));
        s = Accept(s.CreatePosition(staff, Position("STAFF", ops), Jan1));
        s = Accept(s.CreateLocation(brisbane, Location("BNE"), Jan1));
        s = Accept(s.CreateLocation(paris, Location("PAR"), Jan1));
        s = Accept(s.LinkUnitLocation(ops, brisbane, Jan1));
        foreach (var (person, name) in new[] { (ann, "Ann"), (bob, "Bob"), (cat, "Cat") })
            s = s.KnowPerson(person, version: 1, Name.Parse(name)!.Value, start: Jan1, end: null);
        return new(s, ops, lead, staff, brisbane, paris, ann, bob, cat);
    }

    internal static PlacementDetails Placement(PersonId person, PositionId position, LocationId location, decimal fte = 1m, bool primary = true, PlacementType type = PlacementType.Substantive, PlacementId? covers = null) =>
        new(person, position, location, Fte.Parse(fte)!.Value, type, covers, primary);

    [Fact]
    public void A_placement_exists_from_its_start_to_its_end()
    {
        var x = Build();
        var id = PlacementId.New();

        var s = Accept(x.Structure.StartPlacement(id, Placement(x.Ann, x.Staff, x.Brisbane), start: Mar1, end: Mar1.AddDays(9)));

        Assert.Empty(s.PlacementsAsAt(Mar1.AddDays(-1)));
        Assert.Equal(id, Assert.Single(s.PlacementsAsAt(Mar1)).Id);
        Assert.Single(s.PlacementsAsAt(Mar1.AddDays(9)));
        Assert.Empty(s.PlacementsAsAt(Mar1.AddDays(10)));
    }

    [Fact]
    public void A_placement_needs_a_known_person_active_on_its_start_date()
    {
        var x = Build();
        var late = PersonId.New();
        var s = x.Structure.KnowPerson(late, 1, Name.Parse("Late")!.Value, start: Mar1, end: null);

        Assert.Equal(Rejection.UnknownPerson, Reject(s.StartPlacement(PlacementId.New(), Placement(PersonId.New(), x.Staff, x.Brisbane), Mar1, null)));
        Assert.Equal(Rejection.PersonNotActive, Reject(s.StartPlacement(PlacementId.New(), Placement(late, x.Staff, x.Brisbane), Jan1, null)));
        Accept(s.StartPlacement(PlacementId.New(), Placement(late, x.Staff, x.Brisbane), Mar1, null));
    }

    [Fact]
    public void A_placement_needs_its_position_open_and_its_location_linked_to_the_positions_unit()
    {
        var x = Build();

        Assert.Equal(Rejection.UnknownPosition, Reject(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Ann, PositionId.New(), x.Brisbane), Mar1, null)));
        Assert.Equal(Rejection.LocationNotLinked, Reject(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, x.Paris), Mar1, null)));
    }

    [Fact]
    public void A_person_has_at_most_one_primary_placement_on_any_date()
    {
        var x = Build();
        var s = Accept(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, x.Brisbane, fte: 0.5m), Jan1, null));

        Assert.Equal(Rejection.SecondPrimary, Reject(s.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Lead, x.Brisbane, fte: 0.5m), Mar1, null)));
        Accept(s.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Lead, x.Brisbane, fte: 0.5m, primary: false), Mar1, null));
    }

    [Fact]
    public void Substantive_job_shares_must_fit_within_the_positions_fte()
    {
        var x = Build();
        var s = Accept(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, x.Brisbane, fte: 0.6m), Jan1, null));

        Assert.Equal(Rejection.FteExceeded, Reject(s.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Staff, x.Brisbane, fte: 0.5m), Mar1, null)));
        s = Accept(s.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Staff, x.Brisbane, fte: 0.4m), Mar1, null));
        Assert.Equal(Rejection.FteExceeded, Reject(s.ChangePosition(x.Staff, Revision.Initial, Position("STAFF", x.Ops, fte: 0.8m), Mar1)));
    }

    [Fact]
    public void An_acting_placement_covers_one_substantive_placement_in_the_same_position_or_a_vacancy()
    {
        var x = Build();
        var (annLead, annStaff) = (PlacementId.New(), PlacementId.New());
        var s = Accept(x.Structure.StartPlacement(annLead, Placement(x.Ann, x.Lead, x.Brisbane), Jan1, null));
        s = Accept(s.StartPlacement(annStaff, Placement(x.Cat, x.Staff, x.Brisbane), Jan1, null));

        s = Accept(s.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Lead, x.Brisbane, primary: false, type: PlacementType.Acting, covers: annLead), Mar1, Mar1.AddDays(30)));

        Assert.Equal(Rejection.AlreadyCovered, Reject(s.StartPlacement(PlacementId.New(), Placement(x.Cat, x.Lead, x.Brisbane, primary: false, type: PlacementType.Acting, covers: annLead), Mar1.AddDays(10), null)));
        Assert.Equal(Rejection.InvalidCover, Reject(s.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Staff, x.Brisbane, primary: false, type: PlacementType.Acting, covers: annLead), Mar1.AddDays(40), null)));
        Assert.Equal(Rejection.InvalidCover, Reject(s.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Staff, x.Brisbane, primary: false, covers: annStaff), Mar1.AddDays(40), null)));
        Accept(s.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Staff, x.Brisbane, primary: false, type: PlacementType.Acting), Mar1.AddDays(40), null));
    }

    [Fact]
    public void Ending_a_placement_checks_its_revision_and_ends_it_after_its_last_day()
    {
        var x = Build();
        var id = PlacementId.New();
        var s = Accept(x.Structure.StartPlacement(id, Placement(x.Ann, x.Staff, x.Brisbane), Jan1, null));

        Assert.Equal(Rejection.StaleRevision, Reject(s.EndPlacement(id, Revision.Initial.Next(), Mar1)));
        Assert.Equal(Rejection.UnknownPlacement, Reject(s.EndPlacement(PlacementId.New(), Revision.Initial, Mar1)));
        s = Accept(s.EndPlacement(id, Revision.Initial, Mar1));
        Assert.Empty(s.PlacementsAsAt(Mar1.AddDays(1)));
    }

    [Fact]
    public void Changing_a_placement_from_a_date_is_validated_like_starting_one()
    {
        var x = Build();
        var id = PlacementId.New();
        var s = Accept(x.Structure.StartPlacement(id, Placement(x.Ann, x.Staff, x.Brisbane), Jan1, null));

        Assert.Equal(Rejection.LocationNotLinked, Reject(s.ChangePlacement(id, Revision.Initial, Placement(x.Ann, x.Staff, x.Paris), Mar1)));
        s = Accept(s.ChangePlacement(id, Revision.Initial, Placement(x.Ann, x.Staff, x.Brisbane, fte: 0.5m), Mar1));
        Assert.Equal(0.5m, Assert.Single(s.PlacementsAsAt(Mar1)).Details.Fte.Value);
        Assert.Equal(1m, Assert.Single(s.PlacementsAsAt(Jan1)).Details.Fte.Value);
    }

    [Fact]
    public void Open_placements_block_closing_their_position_or_location_and_removing_their_link()
    {
        var x = Build();
        var s = Accept(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, x.Brisbane), Jan1, null));

        Assert.Equal(Rejection.OpenPlacements, Reject(s.ClosePosition(x.Staff, Revision.Initial, Mar1)));
        Assert.Equal(Rejection.LinkInUse, Reject(s.UnlinkUnitLocation(x.Ops, x.Brisbane, Mar1)));
        Assert.Equal(Rejection.OpenPlacements, Reject(s.CloseLocation(x.Brisbane, Revision.Initial, Mar1)));
    }

    [Fact]
    public void A_departed_person_has_open_placements_ended_on_their_end_date_leaving_the_position_vacant()
    {
        var x = Build();
        var s = Accept(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, x.Brisbane), Jan1, null));

        s = s.PersonDeparted(x.Ann, version: 2, lastDay: Mar1);

        Assert.Single(s.PlacementsAsAt(Mar1));
        Assert.Empty(s.PlacementsAsAt(Mar1.AddDays(1)));
        Assert.Contains(s.PositionsAsAt(Mar1.AddDays(1)), p => p.Id == x.Staff);
    }

    [Fact]
    public void Duplicate_or_older_person_facts_change_nothing()
    {
        var x = Build();
        var s = Accept(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, x.Brisbane), Jan1, null));
        s = s.KnowPerson(x.Ann, version: 3, Name.Parse("Ann Smith")!.Value, start: Jan1, end: null);

        s = s.PersonDeparted(x.Ann, version: 2, lastDay: Mar1).KnowPerson(x.Ann, version: 3, Name.Parse("Stale")!.Value, start: Jan1, end: null);

        Assert.Single(s.PlacementsAsAt(Mar1.AddDays(1)));
        Assert.Equal("Ann Smith", s.Person(x.Ann)!.Name.Value);
    }

    [Fact]
    public void A_correction_fixes_one_placement_version_in_place_and_is_validated()
    {
        var x = Build();
        var id = PlacementId.New();
        var s = Accept(x.Structure.StartPlacement(id, Placement(x.Ann, x.Staff, x.Brisbane, fte: 0.5m), Jan1, null));

        Assert.Equal(Rejection.LocationNotLinked, Reject(s.CorrectPlacement(id, Revision.Initial, Jan1, Placement(x.Ann, x.Staff, x.Paris))));
        s = Accept(s.CorrectPlacement(id, Revision.Initial, Jan1, Placement(x.Ann, x.Staff, x.Brisbane, fte: 0.6m)));
        Assert.Equal(0.6m, Assert.Single(s.PlacementsAsAt(Jan1)).Details.Fte.Value);
    }
}
