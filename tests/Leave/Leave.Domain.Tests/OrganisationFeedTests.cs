using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Company;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>Leave slice 2a: placements, units, managers, HR and work calendars come from Organisation (S2-3).</summary>
public class OrganisationFeedTests
{
    private static readonly DateOnly Start = new(2027, 1, 1);
    private readonly PersonId ann = PersonId.New(), mia = PersonId.New();
    private readonly UnitId payroll = UnitId.New(), sales = UnitId.New();
    private readonly PositionId clerk = PositionId.New();
    private readonly PlacementId placement = PlacementId.New();

    private OrganisationCopy Snapshot(DateOnly? ended = null) => new(
        [new(payroll, Start, "Payroll"), new(sales, Start, "Sales")],
        [new(clerk, Start, new(payroll))],
        [new(placement, Start, new(ann, clerk, 1.0m, true)), .. ended is { } end ? new Following<PlacementId, PlacementDetails>[] { new(placement, end, null) } : []],
        [new(ann, Start, [mia])], [new(mia, Designation.Hr, Start, true)], [new(ann, Start, Aussie)]);

    private LeaveBook Fed(DateOnly? ended = null) => Calendars()
        .BootstrapPeople([new(ann, 1, "Ann Lee", new(EmploymentType.Employee, Start, null)), new(mia, 1, "Mia Fox", new(EmploymentType.Employee, Start, null))], Start)
        .KnowLogin(Subject("ann"), ann).KnowLogin(Subject("mia"), mia)
        .BootstrapOrganisation(Snapshot(ended));

    private decimal Earned(LeaveBook book, DateOnly through) => book.ProjectedBalance(ann, LeaveTypeCode.Annual, through.AddDays(1)).Value;

    [Fact]
    public void The_snapshot_sets_fte_managers_hr_calendars_and_units_and_survives_storage()
    {
        var book = LeaveBook.FromDocument(Fed().ToDocument());

        Assert.True(book.FedByOrganisation);
        Assert.Equal(Hours.Of(31m * 152 / 365).Value, Earned(book, new(2027, 1, 31)));
        Assert.True(As(book, "mia").IsHrAdministrator);
        Assert.Equal(["Payroll", "Sales"], book.UnitsAsAt(Today).Select(u => u.Name));
        book = Accept(book.Request("ann", new(2027, 4, 5), new(2027, 4, 5)));
        Assert.Equal([mia], book.ApproversOf(book.RequestsOf(ann).Single().Id, Today).Managers);
    }

    [Fact]
    public void The_snapshot_replaces_whatever_the_sample_or_an_earlier_copy_held()
    {
        var book = Calendars().WithEmployee(ann, "ann", Start, unit: payroll).KnowUnit(UnitId.New(), "Sample unit").KnowDesignation(ann, Designation.Hr, Start, true)
            .KnowReportingLine(mia, Start, [ann]).BootstrapOrganisation(Snapshot());

        Assert.Equal(Hours.Of(31m * 152 / 365).Value, Earned(book, new(2027, 1, 31)));
        Assert.Equal(["Payroll", "Sales"], book.UnitsAsAt(Today).Select(u => u.Name));
        Assert.False(As(book, "ann").IsHrAdministrator);
    }

    [Fact]
    public void A_change_of_fte_applies_from_its_date_and_an_end_stops_accrual()
    {
        var book = Fed().FollowPlacement(placement, new(2027, 2, 1), new(ann, clerk, 0.5m, true));
        Assert.Equal(Hours.Of((31m + 14m) * 152 / 365).Value, Earned(book, new(2027, 2, 28)));

        book = book.FollowPlacement(placement, new(2027, 2, 15), null);
        Assert.Equal(Hours.Of((31m + 7m) * 152 / 365).Value, Earned(book, new(2027, 2, 28)));
    }

    [Fact]
    public void An_end_drops_later_changes_and_a_placement_withdrawn_before_it_began_never_counts()
    {
        var ended = Fed().FollowPlacement(placement, new(2027, 3, 1), new(ann, clerk, 0.5m, true)).FollowPlacement(placement, new(2027, 2, 1), null);
        Assert.Equal(Hours.Of(31m * 152 / 365).Value, Earned(ended, new(2027, 4, 30)));

        Assert.Equal(0m, Earned(Fed().FollowPlacement(placement, Start, null), new(2027, 4, 30)));
    }

    [Fact]
    public void Repeated_facts_change_nothing()
    {
        var once = Fed().FollowPlacement(placement, new(2027, 2, 1), new(ann, clerk, 0.5m, true));

        var twice = once.FollowPlacement(placement, new(2027, 2, 1), new(ann, clerk, 0.5m, true));

        Assert.Equal(Earned(once, Today), Earned(twice, Today));
    }

    [Fact]
    public void Acting_placements_do_not_accrue()
    {
        var book = Fed().FollowPlacement(PlacementId.New(), Start, new(ann, clerk, 1.0m, false));

        Assert.Equal(Hours.Of(31m * 152 / 365).Value, Earned(book, new(2027, 1, 31)));
    }

    [Fact]
    public void Whos_away_follows_the_position_when_it_moves_to_another_unit()
    {
        var book = Accept(Fed().Request("ann", new(2027, 4, 5), new(2027, 4, 5)));
        var day = new DateOnly(2027, 4, 5);
        Assert.Single(book.WhosAway(payroll, day, day));

        book = book.FollowPosition(clerk, new(2027, 4, 1), sales);

        Assert.Empty(book.WhosAway(payroll, day, day));
        Assert.Equal("Ann Lee", Assert.Single(book.WhosAway(sales, day, day)).DisplayName);
    }

    [Fact]
    public void A_unit_is_listed_under_its_name_on_the_day_until_it_closes()
    {
        var book = Fed().FollowUnit(payroll, new(2027, 6, 1), "Pay and Benefits").FollowUnit(sales, new(2027, 5, 1), null);

        Assert.Equal(["Payroll", "Sales"], book.UnitsAsAt(Today).Select(u => u.Name));
        Assert.Equal(["Pay and Benefits"], book.UnitsAsAt(new(2027, 6, 1)).Select(u => u.Name));
    }

    [Fact]
    public void Without_the_calendars_working_days_a_request_is_refused_but_the_balance_is_shown()
    {
        var book = LeaveBook.Empty.BootstrapPeople([new(ann, 1, "Ann Lee", new(EmploymentType.Employee, Start, null))], Start)
            .KnowLogin(Subject("ann"), ann).BootstrapOrganisation(Snapshot());

        Assert.Equal(Rejection.CalendarYearUnknown, Reject(book.Request("ann", new(2027, 4, 5), new(2027, 4, 5))));
        Assert.IsType<Result<PersonLeave>.Accepted>(book.MyLeave(As(book, "ann")));
    }
}
