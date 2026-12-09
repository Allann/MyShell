using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.PositionTests;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

public class PositionChangeTests
{
    private static readonly DateOnly Feb1 = new(2026, 2, 1);

    /// <summary>Company → Division → Team, each with a head; the team also has a staff position.</summary>
    private sealed record Org(Structure Structure, UnitId Company, UnitId Division, UnitId Team, PositionId Ceo, PositionId Director, PositionId Lead, PositionId Staff);

    private static Org Build()
    {
        var (company, division, team) = (UnitId.New(), UnitId.New(), UnitId.New());
        var (ceo, director, lead, staff) = (PositionId.New(), PositionId.New(), PositionId.New(), PositionId.New());
        var s = Accept(Structure.Empty.CreateUnit(company, Unit("CO", type: UnitType.Company), Jan1));
        s = Accept(s.CreateUnit(division, Unit("DIV", company, type: UnitType.Division), Jan1));
        s = Accept(s.CreateUnit(team, Unit("TEAM", division), Jan1));
        s = Accept(s.CreatePosition(ceo, Position("CEO", company, head: true), Jan1));
        s = Accept(s.CreatePosition(director, Position("DIR", division, head: true), Jan1));
        s = Accept(s.CreatePosition(lead, Position("LEAD", team, head: true), Jan1));
        s = Accept(s.CreatePosition(staff, Position("STAFF", team), Jan1));
        return new(s, company, division, team, ceo, director, lead, staff);
    }

    [Fact]
    public void A_staff_position_is_managed_by_its_units_head_and_a_head_by_the_next_head_up()
    {
        var org = Build();

        Assert.Equal(org.Lead, org.Structure.ManagingPosition(org.Staff, Mar1));
        Assert.Equal(org.Director, org.Structure.ManagingPosition(org.Lead, Mar1));
        Assert.Equal(org.Ceo, org.Structure.ManagingPosition(org.Director, Mar1));
        Assert.Null(org.Structure.ManagingPosition(org.Ceo, Mar1));
    }

    [Fact]
    public void A_unit_without_a_head_passes_its_positions_to_the_next_head_up()
    {
        var org = Build();
        var s = Accept(org.Structure.ClosePosition(org.Lead, Revision.Initial, Jan1));

        Assert.Equal(org.Director, s.ManagingPosition(org.Staff, Mar1));
    }

    [Fact]
    public void An_explicit_reports_to_overrides_the_unit_rule()
    {
        var org = Build();

        var s = Accept(org.Structure.ChangePosition(org.Staff, Revision.Initial, Position("STAFF", org.Team, reportsTo: org.Ceo), Mar1));

        Assert.Equal(org.Lead, s.ManagingPosition(org.Staff, Feb1));
        Assert.Equal(org.Ceo, s.ManagingPosition(org.Staff, Mar1));
    }

    [Fact]
    public void Reports_to_must_name_another_position_open_throughout_and_never_form_a_loop()
    {
        var org = Build();
        var s = org.Structure;

        Assert.Equal(Rejection.UnknownReportsTo, Reject(s.ChangePosition(org.Staff, Revision.Initial, Position("STAFF", org.Team, reportsTo: PositionId.New()), Mar1)));
        Assert.Equal(Rejection.Cycle, Reject(s.ChangePosition(org.Staff, Revision.Initial, Position("STAFF", org.Team, reportsTo: org.Staff), Mar1)));
        // The CEO reporting to a team position would loop back up through the unit rule.
        Assert.Equal(Rejection.Cycle, Reject(s.ChangePosition(org.Ceo, Revision.Initial, Position("CEO", org.Company, head: true, reportsTo: org.Staff), Mar1)));
    }

    [Fact]
    public void Changing_a_position_from_a_date_carries_changed_fields_forward_and_checks_heads()
    {
        var org = Build();
        var s = Accept(org.Structure.ChangePosition(org.Staff, Revision.Initial, Position("STAFF", org.Team, fte: 0.5m), Mar1));
        s = Accept(s.ChangePosition(org.Staff, Revision.Initial.Next(), Position("STAFF", org.Division, fte: 1m), Feb1));

        var march = s.PositionsAsAt(Mar1).Single(p => p.Id == org.Staff).Details;
        Assert.Equal((org.Division, 0.5m), (march.Unit, march.Fte.Value));
        Assert.Equal(Rejection.StaleRevision, Reject(s.ChangePosition(org.Staff, Revision.Initial, Position("STAFF", org.Team), Mar1)));
        Assert.Equal(Rejection.SecondHead, Reject(s.ChangePosition(org.Staff, Revision.Initial.Next().Next(), Position("STAFF", org.Division, head: true), Mar1)));
    }

    [Fact]
    public void A_correction_fixes_one_position_version_in_place()
    {
        var org = Build();

        var s = Accept(org.Structure.CorrectPosition(org.Staff, Revision.Initial, Jan1, Position("STAFF", org.Team, fte: 0.8m)));

        Assert.Equal(0.8m, s.PositionsAsAt(Jan1).Single(p => p.Id == org.Staff).Details.Fte.Value);
        Assert.Equal(Rejection.NoVersionFrom, Reject(s.CorrectPosition(org.Staff, Revision.Initial.Next(), Mar1, Position("STAFF", org.Team))));
        Assert.Equal(Rejection.UnknownPosition, Reject(s.CorrectPosition(PositionId.New(), Revision.Initial, Jan1, Position("STAFF", org.Team))));
    }

    [Fact]
    public void A_position_cannot_close_while_another_position_reports_to_it_after_its_last_day()
    {
        var org = Build();
        var s = Accept(org.Structure.ChangePosition(org.Staff, Revision.Initial, Position("STAFF", org.Team, reportsTo: org.Ceo), Mar1));

        Assert.Equal(Rejection.ReportedTo, Reject(s.ClosePosition(org.Ceo, Revision.Initial, Mar1)));
        s = Accept(s.ClosePosition(org.Staff, Revision.Initial.Next(), Mar1));
        s = Accept(s.ClosePosition(org.Ceo, Revision.Initial, Mar1));
        Assert.DoesNotContain(s.PositionsAsAt(Mar1.AddDays(1)), p => p.Id == org.Ceo);
    }

    [Fact]
    public void Moving_a_unit_is_rejected_when_it_would_close_a_reporting_loop()
    {
        var org = Build();
        var (other, partner) = (UnitId.New(), PositionId.New());
        var s = Accept(org.Structure.CreateUnit(other, Unit("OTHER", type: UnitType.Company), Jan1));
        s = Accept(s.CreatePosition(partner, Position("PARTNER", other, head: true), Jan1));
        s = Accept(s.ChangePosition(org.Ceo, Revision.Initial, Position("CEO", org.Company, head: true, reportsTo: partner), Jan1));

        // Under the company, PARTNER would be managed by the CEO, who reports to PARTNER.
        Assert.Equal(Rejection.Cycle, Reject(s.ChangeUnit(other, Revision.Initial, Unit("OTHER", org.Company, type: UnitType.Company), Mar1)));
    }
}
