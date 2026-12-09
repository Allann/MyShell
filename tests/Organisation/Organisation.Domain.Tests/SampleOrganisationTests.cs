using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

/// <summary>AC-12: the developer-only sample organisation.</summary>
public class SampleOrganisationTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);
    private static readonly Structure Sample = Accept(Structure.Empty.WithSampleOrganisation(Today));

    private static UnitView UnitByCode(Structure s, string code, DateOnly date) => s.UnitsAsAt(date).Single(u => u.Details.Code.Value == code);
    private static PositionView PositionByCode(Structure s, string code) => s.PositionsAsAt(Today).Single(p => p.Details.Code.Value == code);
    private static LocationView LocationByCode(Structure s, string code) => s.LocationsAsAt(Today).Single(l => l.Details.Code.Value == code);
    private static PersonId Holder(Structure s, string positionCode) => s.OccupantsOf(PositionByCode(s, positionCode).Id, Today)[0];
    private static string NameOf(Structure s, PersonId person) => s.Person(person)!.Name.Value;

    [Fact]
    public void It_loads_a_company_with_divisions_departments_and_teams_and_an_hr_unit()
    {
        var types = Sample.UnitsAsAt(Today).GroupBy(u => u.Details.Type).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(1, types[UnitType.Company]);
        Assert.Equal(3, types[UnitType.Division]);
        Assert.True(types[UnitType.Department] >= 2 && types[UnitType.Team] >= 2);
        Assert.Equal(Designation.Parse("HR"), UnitByCode(Sample, "PC", Today).Details.Designation);
        Assert.NotEmpty(Sample.HoldersOf(Designation.Parse("HR")!.Value, Today));
    }

    [Fact]
    public void It_loads_about_25_people_labelled_as_sample_data_and_creates_no_calendars()
    {
        // Calendars come only from Calendar (event delivery AC-11).
        var document = Sample.ToDocument();
        Assert.InRange(document.People.Count, 20, 30);
        Assert.All(document.People, p => Assert.EndsWith("(sample)", p.Name.Value));
        Assert.Empty(document.Calendars);
    }

    [Fact]
    public void Brisbane_gets_the_aussie_calendar_when_the_copy_knows_it_and_its_floors_inherit_it_while_paris_gets_none()
    {
        var aussie = CalendarId.New();
        var sample = Accept(Structure.Empty.KnowCalendar(aussie, 1, Name.Parse("Aussie")!.Value).KnowCalendar(CalendarId.New(), 1, Name.Parse("Other")!.Value).WithSampleOrganisation(Today));
        var floors = sample.LocationsAsAt(Today).Where(l => l.Details.Type == LocationType.Floor).ToList();
        Assert.Equal(2, floors.Count);
        Assert.All(floors, f => Assert.Null(f.Details.Calendar));
        Assert.All(floors, f => Assert.Equal(aussie, sample.EffectiveCalendar(f.Id, Today)));
        Assert.Equal(aussie, LocationByCode(sample, "BNE").Details.Calendar);
        Assert.Null(sample.EffectiveCalendar(LocationByCode(sample, "PAR").Id, Today));
    }

    [Fact]
    public void Without_an_aussie_calendar_in_the_copy_brisbane_gets_no_calendar()
    {
        Assert.Null(LocationByCode(Sample, "BNE").Details.Calendar);
        var retired = CalendarId.New();
        var sample = Accept(Structure.Empty.KnowCalendar(retired, 1, Name.Parse("Aussie")!.Value).RetireCalendar(retired, 2).WithSampleOrganisation(Today));
        Assert.Null(LocationByCode(sample, "BNE").Details.Calendar);
    }

    [Fact]
    public void A_brisbane_position_reports_explicitly_to_a_paris_position()
    {
        var analyst = Holder(Sample, "DATA-ANALYST");
        var line = Sample.ManagerOf(analyst, Today)!;

        Assert.Equal(ReportingReason.ExplicitReportsTo, line.Steps[0].Reason);
        Assert.Equal(PositionByCode(Sample, "CDO").Id, line.ManagingPosition);
        var paris = LocationByCode(Sample, "PAR").Id;
        Assert.Contains(Sample.PlacementsAsAt(Today), p => p.Details.Position == line.ManagingPosition && p.Details.Location == paris);
    }

    [Fact]
    public void Payroll_officers_have_two_job_sharing_managers()
    {
        var line = Sample.ManagerOf(Holder(Sample, "PAY-OFF-1"), Today)!;
        Assert.Equal(PositionByCode(Sample, "PAY-LEAD").Id, line.ManagingPosition);
        Assert.Equal(2, line.Managers.Count);
    }

    [Fact]
    public void An_acting_delivery_manager_covers_long_service_leave_and_the_vacant_support_lead_escalates_to_them()
    {
        var support = Holder(Sample, "SUP-OFF-1");
        var line = Sample.ManagerOf(support, Today)!;

        Assert.Equal([(PositionByCode(Sample, "SUP-LEAD").Id, true), (PositionByCode(Sample, "DEL-MGR").Id, false)], line.Steps.Select(s => (s.Position, s.Vacant)));
        var acting = Assert.Single(line.Managers);
        Assert.Contains(Sample.PlacementsAsAt(Today), p => p.Details.Person == acting && p.Details.Type == PlacementType.Acting && p.Details.Covers is not null);
        var afterLeave = Sample.ManagerOf(support, Today.AddDays(90))!;
        Assert.NotEqual(acting, Assert.Single(afterLeave.Managers));
    }

    [Fact]
    public void A_head_reports_to_its_parent_units_head()
    {
        var line = Sample.ManagerOf(Holder(Sample, "FIN-MGR"), Today)!;
        Assert.Equal((PositionByCode(Sample, "DIR-CORP").Id, ReportingReason.HeadAbove), (line.ManagingPosition, line.Steps[0].Reason));
    }

    [Fact]
    public void A_future_dated_restructure_moves_the_platform_team_next_month()
    {
        var nextMonth = new DateOnly(Today.Year, Today.Month, 1).AddMonths(1);
        Assert.Equal(UnitByCode(Sample, "ENG", Today).Id, UnitByCode(Sample, "PLAT", Today).Details.Parent);
        Assert.Equal(UnitByCode(Sample, "TECH", nextMonth).Id, UnitByCode(Sample, "PLAT", nextMonth).Details.Parent);
    }

    [Fact]
    public void Running_it_again_creates_and_changes_nothing_even_on_a_later_day()
    {
        var again = Accept(Sample.WithSampleOrganisation(Today.AddDays(40)));

        Assert.Empty(again.FactsSince(Sample));
    }

    [Fact]
    public void Running_it_again_keeps_edits_made_to_sample_records()
    {
        var pay = UnitByCode(Sample, "PAY", Today);
        var edited = Accept(Sample.ChangeUnit(pay.Id, pay.Revision, pay.Details with { Name = Name.Parse("Payroll & Benefits")!.Value }, Today));

        var again = Accept(edited.WithSampleOrganisation(Today));

        Assert.Equal("Payroll & Benefits", UnitByCode(again, "PAY", Today).Details.Name.Value);
        Assert.Empty(again.FactsSince(edited));
    }
}
