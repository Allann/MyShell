using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Company;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>AC-8: changes arriving through the replicas after a request was made.</summary>
public class EdgeCaseTests
{
    private static readonly PersonId Ann = PersonId.New(), Mia = PersonId.New();
    private static readonly DateOnly LongAgo = new(2026, 1, 1);
    private static readonly DayOfWeek[] MondayToFriday = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    private static LeaveBook Team() => Calendars()
        .WithEmployee(Ann, "ann", LongAgo).WithOpening(Ann, new(2027, 1, 1), 40m)
        .WithEmployee(Mia, "mia", LongAgo)
        .KnowReportingLine(Ann, LongAgo, [Mia]);

    private static LeaveBook Submit(LeaveBook book, DateOnly from, DateOnly to, bool approve)
    {
        book = Accept(book.Request("ann", from, to));
        var request = book.RequestsOf(Ann).Last();
        return approve ? Accept(book.Approve(As(book, "mia"), request.Id, request.Revision)) : book;
    }

    /// <summary>2027 as Calendar republishes it with a new holiday on Wednesday 7 April.</summary>
    private static CalendarYear WithApril7() => new(2027, MondayToFriday, new Dictionary<DateOnly, string>
    {
        [new(2027, 4, 7)] = "Special holiday",
        [new(2027, 12, 25)] = "Christmas Day",
        [new(2027, 12, 26)] = "Boxing Day",
        [new(2027, 12, 27)] = "Christmas Day (additional)",
        [new(2027, 12, 28)] = "Boxing Day (additional)",
    });

    [Fact]
    public void A_holiday_added_after_approval_recalculates_the_deduction_and_adjusts_the_ledger()
    {
        var book = Submit(Team(), new(2027, 4, 5), new(2027, 4, 9), approve: true);

        book = book.KnowCalendarYear(Aussie, WithApril7());

        var request = Assert.Single(book.RequestsOf(Ann));
        Assert.Equal(30.4m, request.Deduction.Value);
        var adjustment = book.Ledger(Ann, LeaveTypeCode.Annual).Last();
        Assert.Equal(LedgerEntryKind.Deduction, adjustment.Kind);
        Assert.Equal(7.6m, adjustment.Amount.Value);
        Assert.Contains("recalculated", adjustment.Reason);
        Assert.Equal(9.6m, book.Balance(Ann, LeaveTypeCode.Annual).Value);
    }

    [Fact]
    public void A_holiday_added_while_pending_changes_the_deduction_without_a_ledger_entry()
    {
        var book = Submit(Team(), new(2027, 4, 5), new(2027, 4, 9), approve: false);

        book = book.KnowCalendarYear(Aussie, WithApril7());

        Assert.Equal(30.4m, Assert.Single(book.RequestsOf(Ann)).Deduction.Value);
        Assert.Equal(40m, book.Balance(Ann, LeaveTypeCode.Annual).Value);
    }

    [Fact]
    public void A_departure_cancels_approved_leave_from_the_end_date_and_records_it_in_the_ledger()
    {
        var book = Submit(Team(), new(2027, 4, 5), new(2027, 4, 9), approve: true);
        book = Submit(book, new(2027, 4, 12), new(2027, 4, 16), approve: true);

        book = book.KnowPerson(Ann, "ann", [new EmploymentPeriod(EmploymentType.Employee, LongAgo, new(2027, 4, 7))]);

        var requests = book.RequestsOf(Ann);
        Assert.Equal(new DateOnly(2027, 4, 7), requests[0].To);
        Assert.Equal(22.8m, requests[0].Deduction.Value);
        Assert.Equal(RequestStatus.Approved, requests[0].Status);
        Assert.Equal(RequestStatus.Cancelled, requests[1].Status);
        Assert.Equal(40m - 22.8m, book.Balance(Ann, LeaveTypeCode.Annual).Value);
    }

    [Fact]
    public void A_departure_cancels_pending_leave_after_the_end_date()
    {
        var book = Submit(Team(), new(2027, 4, 12), new(2027, 4, 16), approve: false);

        book = book.KnowPerson(Ann, "ann", [new EmploymentPeriod(EmploymentType.Employee, LongAgo, new(2027, 4, 7))]);

        Assert.Equal(RequestStatus.Cancelled, Assert.Single(book.RequestsOf(Ann)).Status);
    }
}
