using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.LocationTests;
using static Organisation.Domain.Tests.PlacementTests;
using static Organisation.Domain.Tests.PositionTests;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

/// <summary>Published facts (AC-4c, AC-6c, AC-7, AC-7a, AC-9a): derived by comparing the structure before and after a change.</summary>
public class FactTests
{
    private static readonly DateOnly Apr1 = new(2026, 4, 1);

    private static IReadOnlyList<(string Type, DateOnly Effective)> Kinds(IEnumerable<Fact> facts) => [.. facts.Select(f => (f.Type, f.Effective))];

    [Fact]
    public void Unit_changes_publish_created_changed_moved_and_closed_with_their_effective_dates()
    {
        var (a, b) = (UnitId.New(), UnitId.New());
        var s0 = Accept(Structure.Empty.CreateUnit(a, Unit("A"), Jan1));
        Assert.Equal([("orgUnit.created", Jan1)], Kinds(s0.FactsSince(Structure.Empty)));

        var s1 = Accept(s0.CreateUnit(b, Unit("B"), Jan1));
        var s2 = Accept(s1.ChangeUnit(b, Revision.Initial, Unit("B", name: "Renamed"), Mar1));
        Assert.Equal([("orgUnit.changed", Mar1)], Kinds(s2.FactsSince(s1)));

        var s3 = Accept(s2.ChangeUnit(b, Revision.Initial.Next(), Unit("B", a, "Renamed"), Apr1));
        Assert.Equal([("orgUnit.moved", Apr1)], Kinds(s3.FactsSince(s2)));

        var s4 = Accept(s3.CloseUnit(b, Revision.Initial.Next().Next(), Apr1));
        Assert.Equal([("orgUnit.closed", Apr1.AddDays(1))], Kinds(s4.FactsSince(s3)));
    }

    [Fact]
    public void A_future_dated_change_is_published_now_and_a_later_correction_republishes_it()
    {
        var a = UnitId.New();
        var s0 = Accept(Structure.Empty.CreateUnit(a, Unit("A"), Jan1));
        var s1 = Accept(s0.ChangeUnit(a, Revision.Initial, Unit("A", name: "Future"), Apr1));
        var s2 = Accept(s1.CorrectUnit(a, Revision.Initial.Next(), Apr1, Unit("A", name: "Corrected")));

        var corrected = Assert.IsType<UnitFact>(Assert.Single(s2.FactsSince(s1)));
        Assert.Equal(("orgUnit.changed", Apr1, "Corrected"), (corrected.Type, corrected.Effective, corrected.Details!.Name.Value));
    }

    [Fact]
    public void Position_location_link_and_placement_changes_publish_their_entity_facts()
    {
        var x = Build();
        var id = PlacementId.New();
        var s1 = Accept(x.Structure.StartPlacement(id, Placement(x.Ann, x.Staff, x.Brisbane), Jan1, null));
        Assert.Contains(("placement.started", Jan1), Kinds(s1.FactsSince(x.Structure)));

        var s2 = Accept(s1.EndPlacement(id, Revision.Initial, Mar1));
        Assert.Contains(("placement.ended", Mar1.AddDays(1)), Kinds(s2.FactsSince(s1)));

        var s3 = Accept(s2.ChangePosition(x.Staff, Revision.Initial, Position("STAFF", x.Ops, fte: 0.5m), Apr1));
        Assert.Equal([("position.changed", Apr1)], Kinds(s3.FactsSince(s2)));

        var s4 = Accept(s3.LinkUnitLocation(x.Ops, x.Paris, Apr1));
        Assert.Equal([("unitLocation.added", Apr1)], Kinds(s4.FactsSince(s3)));
        var s5 = Accept(s4.UnlinkUnitLocation(x.Ops, x.Paris, Apr1));
        Assert.Equal([("unitLocation.removed", Apr1.AddDays(1))], Kinds(s5.FactsSince(s4)));

        var s6 = Accept(s5.ChangeLocation(x.Paris, Revision.Initial, Location("PAR", x.Brisbane), Apr1));
        Assert.Equal([("location.moved", Apr1)], Kinds(s6.FactsSince(s5)));
    }

    [Fact]
    public void An_acting_manager_publishes_reporting_lines_for_the_direct_reports_only_and_again_when_it_ends()
    {
        var x = Build();
        var lead = PlacementId.New();
        var s0 = Accept(x.Structure.StartPlacement(lead, Placement(x.Ann, x.Lead, x.Brisbane), Jan1, null));
        s0 = Accept(s0.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Staff, x.Brisbane), Jan1, null));

        var s1 = Accept(s0.StartPlacement(PlacementId.New(), Placement(x.Cat, x.Lead, x.Brisbane, primary: false, type: PlacementType.Acting, covers: lead), Mar1, Mar1.AddDays(30)));

        var lines = s1.FactsSince(s0).OfType<ReportingLineFact>().ToList();
        Assert.All(lines, f => Assert.Equal(x.Bob, f.Person));
        Assert.Equal([(Mar1, x.Cat), (Mar1.AddDays(31), x.Ann)], lines.Select(f => (f.Effective, Assert.Single(f.Managers))));
    }

    [Fact]
    public void Filling_a_vacancy_publishes_the_new_manager_for_the_people_affected()
    {
        var x = Build();
        var s0 = Accept(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Staff, x.Brisbane), Jan1, null));

        var s1 = Accept(s0.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Lead, x.Brisbane), Mar1, null));

        var line = Assert.Single(s1.FactsSince(s0).OfType<ReportingLineFact>());
        Assert.Equal((x.Bob, Mar1, x.Lead), (line.Person, line.Effective, line.ManagingPosition));
    }

    [Fact]
    public void A_correction_to_a_past_period_republishes_the_derived_facts_it_changes()
    {
        var x = Build();
        var bob = PlacementId.New();
        var s0 = Accept(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Lead, x.Brisbane), Jan1, null));
        s0 = Accept(s0.StartPlacement(bob, Placement(x.Bob, x.Lead, x.Brisbane, primary: false, type: PlacementType.Acting), Jan1, null));
        s0 = Accept(s0.StartPlacement(PlacementId.New(), Placement(x.Cat, x.Staff, x.Brisbane, fte: 0.5m), Jan1, null));

        // Bob was recorded as also acting in the lead position by mistake; he was actually in a staff job share.
        var s1 = Accept(s0.CorrectPlacement(bob, Revision.Initial, Jan1, Placement(x.Bob, x.Lead, x.Brisbane, primary: false, type: PlacementType.Acting, covers: null) with { Position = x.Staff, Type = PlacementType.Substantive, Fte = Fte.Parse(0.5m)!.Value }));

        Assert.Contains(s1.FactsSince(s0).OfType<ReportingLineFact>(), f => f.Person == x.Cat && f.Effective == Jan1 && f.Managers.SequenceEqual([x.Ann]));
    }

    [Fact]
    public void A_parents_calendar_change_publishes_work_calendars_only_for_people_who_inherit_it()
    {
        var x = Build();
        var (aussie, france, floor) = (CalendarId.New(), CalendarId.New(), LocationId.New());
        var s0 = x.Structure.KnowCalendar(aussie, 1, Code.Parse("AUS")!.Value, Name.Parse("Aussie")!.Value).KnowCalendar(france, 1, Code.Parse("FRA")!.Value, Name.Parse("France")!.Value);
        s0 = Accept(s0.CreateLocation(floor, Location("F1", x.Brisbane, LocationType.Floor, calendar: france), Jan1));
        s0 = Accept(s0.LinkUnitLocation(x.Ops, floor, Jan1));
        s0 = Accept(s0.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, x.Brisbane, fte: 0.5m), Jan1, null));
        s0 = Accept(s0.StartPlacement(PlacementId.New(), Placement(x.Bob, x.Staff, floor, fte: 0.5m), Jan1, null));

        var s1 = Accept(s0.ChangeLocation(x.Brisbane, Revision.Initial, Location("BNE", calendar: aussie), Mar1));

        var fact = Assert.Single(s1.FactsSince(s0).OfType<WorkCalendarFact>());
        Assert.Equal((x.Ann, Mar1, (CalendarId?)aussie), (fact.Person, fact.Effective, fact.Calendar));
    }

    [Fact]
    public void Designations_are_published_when_placements_start_and_when_the_designation_moves()
    {
        var x = Build();
        var hr = Designation.Parse("HR")!.Value;
        var other = UnitId.New();
        var s0 = Accept(x.Structure.ChangeUnit(x.Ops, Revision.Initial, Unit("OPS") with { Designation = hr }, Jan1));
        s0 = Accept(s0.CreateUnit(other, Unit("OTHER"), Jan1));
        s0 = Accept(s0.CreatePosition(PositionId.New(), Position("OTHERSTAFF", other), Jan1));

        var s1 = Accept(s0.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, x.Brisbane), Mar1, null));
        var started = Assert.Single(s1.FactsSince(s0).OfType<DesignationFact>());
        Assert.Equal((x.Ann, hr, true, Mar1), (started.Person, started.Designation, started.Held, started.Effective));

        var s2 = Accept(s1.ChangeUnit(x.Ops, Revision.Initial.Next(), Unit("OPS"), Apr1));
        var lost = Assert.Single(s2.FactsSince(s1).OfType<DesignationFact>());
        Assert.Equal((x.Ann, false, Apr1), (lost.Person, lost.Held, lost.Effective));
    }

    [Fact]
    public void Replica_updates_that_change_nothing_publish_nothing()
    {
        var x = Build();
        Assert.Empty(x.Structure.KnowPerson(x.Ann, 1, Name.Parse("Stale")!.Value, Jan1, null).FactsSince(x.Structure));
    }
}
