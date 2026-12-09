using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.LocationTests;
using static Organisation.Domain.Tests.PlacementTests;
using static Organisation.Domain.Tests.PositionTests;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

/// <summary>The reporting-line rule (AC-6, AC-6b, AC-6c) on one small organisation.</summary>
public class ReportingLineTests
{
    /// <summary>
    /// Company (CEO) → Division (DIR) → Team (LEAD, STAFF) and a headless Projects unit (ANALYST) under Division.
    /// Everyone works in Brisbane; Ceo, Dir, Lead and Staff people fill the matching positions from 1 January.
    /// </summary>
    private sealed record Org(Structure S, LocationId Bne, PositionId Ceo, PositionId Dir, PositionId Lead, PositionId Staff, PositionId Analyst,
        PersonId CeoPerson, PersonId DirPerson, PersonId LeadPerson, PersonId StaffPerson, PersonId AnalystPerson, PersonId Spare, PlacementId LeadPlacement);

    private static Org Build()
    {
        var (company, division, team, projects) = (UnitId.New(), UnitId.New(), UnitId.New(), UnitId.New());
        var (ceo, dir, lead, staff, analyst) = (PositionId.New(), PositionId.New(), PositionId.New(), PositionId.New(), PositionId.New());
        var bne = LocationId.New();
        var s = Accept(Structure.Empty.CreateUnit(company, Unit("CO", type: UnitType.Company), Jan1));
        s = Accept(s.CreateUnit(division, Unit("DIV", company, type: UnitType.Division), Jan1));
        s = Accept(s.CreateUnit(team, Unit("TEAM", division), Jan1));
        s = Accept(s.CreateUnit(projects, Unit("PROJ", division), Jan1));
        s = Accept(s.CreateLocation(bne, Location("BNE"), Jan1));
        foreach (var unit in new[] { company, division, team, projects }) s = Accept(s.LinkUnitLocation(unit, bne, Jan1));
        s = Accept(s.CreatePosition(ceo, Position("CEO", company, head: true), Jan1));
        s = Accept(s.CreatePosition(dir, Position("DIR", division, head: true), Jan1));
        s = Accept(s.CreatePosition(lead, Position("LEAD", team, head: true), Jan1));
        s = Accept(s.CreatePosition(staff, Position("STAFF", team), Jan1));
        s = Accept(s.CreatePosition(analyst, Position("ANALYST", projects), Jan1));

        var people = Enumerable.Range(0, 6).Select(_ => PersonId.New()).ToArray();
        foreach (var (person, i) in people.Select((p, i) => (p, i))) s = s.KnowPerson(person, 1, Name.Parse("Person " + i)!.Value, Jan1, null);
        var leadPlacement = PlacementId.New();
        s = Accept(s.StartPlacement(PlacementId.New(), Placement(people[0], ceo, bne), Jan1, null));
        s = Accept(s.StartPlacement(PlacementId.New(), Placement(people[1], dir, bne), Jan1, null));
        s = Accept(s.StartPlacement(leadPlacement, Placement(people[2], lead, bne), Jan1, null));
        s = Accept(s.StartPlacement(PlacementId.New(), Placement(people[3], staff, bne), Jan1, null));
        s = Accept(s.StartPlacement(PlacementId.New(), Placement(people[4], analyst, bne), Jan1, null));
        return new(s, bne, ceo, dir, lead, staff, analyst, people[0], people[1], people[2], people[3], people[4], people[5], leadPlacement);
    }

    private static void AssertManagers(Structure s, PersonId person, DateOnly date, PositionId? position, params PersonId[] managers)
    {
        var line = s.ManagerOf(person, date);
        Assert.NotNull(line);
        Assert.Equal(position, line.ManagingPosition);
        Assert.Equal(managers.ToHashSet(), line.Managers.ToHashSet());
    }

    [Fact]
    public void Staff_report_to_their_units_head_and_heads_to_the_next_head_up()
    {
        var o = Build();
        AssertManagers(o.S, o.StaffPerson, Mar1, o.Lead, o.LeadPerson);
        AssertManagers(o.S, o.LeadPerson, Mar1, o.Dir, o.DirPerson);
        AssertManagers(o.S, o.DirPerson, Mar1, o.Ceo, o.CeoPerson);
    }

    [Fact]
    public void A_unit_without_a_head_reports_to_the_next_head_up()
    {
        var o = Build();
        AssertManagers(o.S, o.AnalystPerson, Mar1, o.Dir, o.DirPerson);
    }

    [Fact]
    public void The_top_of_the_organisation_has_no_manager()
    {
        var o = Build();
        AssertManagers(o.S, o.CeoPerson, Mar1, null);
    }

    [Fact]
    public void An_explicit_reports_to_names_the_managing_position()
    {
        var o = Build();
        var s = Accept(o.S.ChangePosition(o.Staff, Revision.Initial, Position("STAFF", o.S.PositionsAsAt(Jan1).Single(p => p.Id == o.Staff).Details.Unit, reportsTo: o.Ceo), Mar1));

        AssertManagers(s, o.StaffPerson, Jan1, o.Lead, o.LeadPerson);
        AssertManagers(s, o.StaffPerson, Mar1, o.Ceo, o.CeoPerson);
    }

    [Fact]
    public void An_acting_occupant_replaces_the_covered_manager_for_the_acting_dates_only()
    {
        var o = Build();
        var s = Accept(o.S.StartPlacement(PlacementId.New(), Placement(o.Spare, o.Lead, o.Bne, primary: false, type: PlacementType.Acting, covers: o.LeadPlacement), Mar1, Mar1.AddDays(30)));

        AssertManagers(s, o.StaffPerson, Mar1.AddDays(-1), o.Lead, o.LeadPerson);
        AssertManagers(s, o.StaffPerson, Mar1, o.Lead, o.Spare);
        AssertManagers(s, o.StaffPerson, Mar1.AddDays(31), o.Lead, o.LeadPerson);
    }

    [Fact]
    public void A_job_shared_managing_position_returns_every_occupant()
    {
        var o = Build();
        var s = Accept(o.S.ChangePlacement(o.LeadPlacement, Revision.Initial, Placement(o.LeadPerson, o.Lead, o.Bne, fte: 0.5m), Mar1));
        s = Accept(s.StartPlacement(PlacementId.New(), Placement(o.Spare, o.Lead, o.Bne, fte: 0.5m), Mar1, null));

        AssertManagers(s, o.StaffPerson, Mar1, o.Lead, o.LeadPerson, o.Spare);
    }

    [Fact]
    public void A_vacant_managing_position_escalates_to_the_next_filled_one_up()
    {
        var o = Build();
        var s = Accept(o.S.EndPlacement(o.LeadPlacement, Revision.Initial, Mar1));

        AssertManagers(s, o.StaffPerson, Mar1.AddDays(1), o.Dir, o.DirPerson);
        var line = s.ManagerOf(o.StaffPerson, Mar1.AddDays(1))!;
        Assert.Equal([(o.Lead, ReportingReason.UnitHead, true), (o.Dir, ReportingReason.HeadAbove, false)],
            line.Steps.Select(step => (step.Position, step.Reason, step.Vacant)));
    }

    [Fact]
    public void An_acting_occupant_of_a_vacancy_fills_the_managing_position()
    {
        var o = Build();
        var s = Accept(o.S.EndPlacement(o.LeadPlacement, Revision.Initial, Mar1));
        s = Accept(s.StartPlacement(PlacementId.New(), Placement(o.Spare, o.Lead, o.Bne, primary: false, type: PlacementType.Acting), Mar1.AddDays(1), null));

        AssertManagers(s, o.StaffPerson, Mar1.AddDays(1), o.Lead, o.Spare);
    }

    [Fact]
    public void A_person_without_a_primary_placement_has_no_reporting_line()
    {
        var o = Build();
        Assert.Null(o.S.ManagerOf(o.Spare, Mar1));
    }

    [Fact]
    public void An_organisation_with_no_head_at_all_gives_no_manager_and_no_steps()
    {
        var x = PlacementTests.Build();
        var s = Accept(x.Structure.StartPlacement(PlacementId.New(), Placement(x.Ann, x.Staff, x.Brisbane), Jan1, null));
        s = Accept(s.ChangePosition(x.Lead, Revision.Initial, Position("LEAD", x.Ops), Jan1));

        var line = s.ManagerOf(x.Ann, Mar1)!;
        Assert.Null(line.ManagingPosition);
        Assert.Empty(line.Managers);
        Assert.Empty(line.Steps);
    }
}
