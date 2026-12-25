using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Company;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>AC-9 and the slice 1 views: my leave, any person's leave for HR administrators, and who's away in a unit.</summary>
public class ViewTests
{
    private static readonly PersonId Ann = PersonId.New(), Mia = PersonId.New(), Bob = PersonId.New();
    private static readonly UnitId Payroll = UnitId.New(), Sales = UnitId.New();
    private static readonly DateOnly LongAgo = new(2026, 1, 1);

    private static LeaveBook Team() => Calendars()
        .WithEmployee(Ann, "ann", LongAgo, unit: Payroll).WithOpening(Ann, new(2027, 1, 1), 40m)
        .WithEmployee(Mia, "mia", LongAgo, unit: Sales).WithOpening(Mia, new(2027, 1, 1), 40m)
        .WithEmployee(Bob, "bob", LongAgo, unit: Sales).WithOpening(Bob, new(2027, 1, 1), 40m)
        .KnowUnit(Payroll, "Payroll").KnowUnit(Sales, "Sales")
        .KnowPlacement(new Placement(PlacementId.New(), Mia, 1.0m, IsSubstantive: false, LongAgo, Unit: Payroll))
        .KnowReportingLine(Ann, LongAgo, [Mia]);

    [Fact]
    public void A_login_with_no_linked_person_gets_a_clear_rejection_not_an_error()
    {
        var book = Team();

        Assert.Equal(Rejection.NotLinked, Reject(book.MyLeave(As(book, "stranger"))));
    }

    [Fact]
    public void My_leave_shows_each_types_balance_projected_balance_ledger_and_my_requests()
    {
        var book = Accept(Team().Request("ann", new(2027, 4, 5), new(2027, 4, 9)));

        var mine = Assert.IsType<Result<PersonLeave>.Accepted>(book.MyLeave(As(book, "ann"))).Value;

        Assert.Equal("ann", mine.DisplayName);
        var annual = mine.Balances.Single(b => b.Type == LeaveTypeCode.Annual);
        Assert.Equal(40m, annual.Balance.Value);
        Assert.Equal(32.4m, annual.Projected.Value);
        Assert.Single(annual.Ledger);
        Assert.Equal(["LR-000001"], mine.Requests.Select(r => r.Number));
        Assert.Equal(2, mine.Balances.Count);
    }

    [Fact]
    public void Only_hr_administrators_see_another_persons_leave()
    {
        var book = Team();

        Assert.Equal(Rejection.Forbidden, Reject(book.LeaveOf(As(book, "mia"), Ann)));
        Assert.IsType<Result<PersonLeave>.Accepted>(book.LeaveOf(AdminOf(book), Ann));
        Assert.IsType<Result<PersonLeave>.Accepted>(book.LeaveOf(As(book, "ann"), Ann));
    }

    [Fact]
    public void Whos_away_lists_the_units_people_with_open_leave_in_the_range()
    {
        var book = Accept(Team().Request("ann", new(2027, 4, 5), new(2027, 4, 9)));
        var annRequest = book.RequestsOf(Ann).Single();
        book = Accept(book.Approve(As(book, "mia"), annRequest.Id, annRequest.Revision));
        book = Accept(book.Request("mia", new(2027, 4, 8), new(2027, 4, 8)));
        book = Accept(book.Request("mia", new(2027, 5, 3), new(2027, 5, 3)));
        book = Accept(book.Request("bob", new(2027, 4, 6), new(2027, 4, 6)));

        var away = book.WhosAway(Payroll, new(2027, 4, 1), new(2027, 4, 30));

        Assert.Equal([("Ann", RequestStatus.Approved), ("Mia", RequestStatus.Requested)],
            away.Select(a => (a.DisplayName == "ann" ? "Ann" : "Mia", a.Request.Status)));
    }

    [Fact]
    public void Hr_administrators_list_known_people_by_name_and_others_cannot()
    {
        var book = Team();

        Assert.Equal(["ann", "bob", "mia"], Assert.IsType<Result<IReadOnlyList<PersonSummary>>.Accepted>(book.People(AdminOf(book))).Value.Select(p => p.DisplayName));
        Assert.Equal(Rejection.Forbidden, Reject(book.People(As(book, "ann"))));
    }

    [Fact]
    public void A_persons_display_name_comes_from_the_people_replica()
    {
        var book = Team();

        Assert.Equal("ann", book.DisplayNameOf(Ann));
        Assert.Null(book.DisplayNameOf(PersonId.New()));
    }

    [Fact]
    public void Units_are_listed_by_name_for_the_whos_away_picker()
    {
        Assert.Equal(["Payroll", "Sales"], Team().UnitsAsAt(Today).Select(u => u.Name));
    }
}
