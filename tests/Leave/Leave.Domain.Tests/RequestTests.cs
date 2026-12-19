using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Company;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>Submitting requests: AC-2 (inactive types), AC-4 (deduction), AC-5 (part days and limits), eligibility and overlaps.</summary>
public class RequestTests
{
    private static readonly PersonId Ann = PersonId.New();

    private static LeaveBook AnnWithForty() => Calendars().WithEmployee(Ann, "ann", new(2026, 1, 1)).WithOpening(Ann, new(2027, 1, 1), 40m);

    private static LeaveRequest Only(LeaveBook book) => Assert.Single(book.RequestsOf(Ann));

    [Fact]
    public void A_full_day_request_deducts_its_working_days_that_are_not_holidays_times_hours_per_day()
    {
        var book = Accept(AnnWithForty().Request("ann", new(2027, 12, 24), new(2027, 12, 31)));

        var request = Only(book);
        Assert.Equal(30.4m, request.Deduction.Value);
        Assert.Equal(RequestStatus.Requested, request.Status);
        Assert.Equal("LR-000001", request.Number);
    }

    [Fact]
    public void Hours_per_day_come_from_the_work_arrangement_on_each_date()
    {
        var book = AnnWithForty();
        book = Accept(book.SetHoursPerDay(AdminOf(book), Ann, new(2027, 12, 29), 8.0m));

        book = Accept(book.Request("ann", new(2027, 12, 24), new(2027, 12, 31)));

        Assert.Equal(31.6m, Only(book).Deduction.Value);
    }

    [Fact]
    public void Only_hr_administrators_change_work_arrangements_and_hours_must_be_positive()
    {
        var book = AnnWithForty();

        Assert.Equal(Rejection.Forbidden, Reject(book.SetHoursPerDay(As(book, "ann"), Ann, Today, 8.0m)));
        Assert.Equal(Rejection.InvalidHours, Reject(book.SetHoursPerDay(AdminOf(book), Ann, Today, 0m)));
    }

    [Fact]
    public void The_projected_balance_includes_accrual_to_the_start_whether_or_not_months_are_posted()
    {
        var book = AnnWithForty();

        Assert.Equal(77.4795m, book.ProjectedBalance(Ann, LeaveTypeCode.Annual, new(2027, 4, 1)).Value);
        Assert.Equal(77.4795m, book.PostAccrual(Today).ProjectedBalance(Ann, LeaveTypeCode.Annual, new(2027, 4, 1)).Value);
    }

    [Fact]
    public void A_part_day_deducts_the_stated_hours()
    {
        var book = Accept(AnnWithForty().Request("ann", new(2027, 4, 7), new(2027, 4, 7), partDayHours: 3.5m));

        Assert.Equal(3.5m, Only(book).Deduction.Value);
        Assert.Equal(3.5m, Only(book).PartDayHours!.Value.Value);
    }

    [Theory]
    [InlineData(3.3)]
    [InlineData(7.6)]
    [InlineData(0)]
    public void A_part_day_must_be_in_quarter_hours_and_less_than_a_working_day(double hours)
    {
        var result = AnnWithForty().Request("ann", new(2027, 4, 7), new(2027, 4, 7), partDayHours: (decimal)hours);

        Assert.Equal(Rejection.InvalidPartDay, Reject(result));
    }

    [Fact]
    public void A_part_day_covers_one_day_only()
    {
        var result = AnnWithForty().Request("ann", new(2027, 4, 7), new(2027, 4, 8), partDayHours: 2m);

        Assert.Equal(Rejection.InvalidPartDay, Reject(result));
    }

    [Fact]
    public void A_part_day_on_a_holiday_or_weekend_is_rejected()
    {
        var book = AnnWithForty();

        Assert.Equal(Rejection.NotWorkingDay, Reject(book.Request("ann", new(2027, 12, 27), new(2027, 12, 27), partDayHours: 2m)));
        Assert.Equal(Rejection.NotWorkingDay, Reject(book.Request("ann", new(2027, 4, 10), new(2027, 4, 10), partDayHours: 2m)));
    }

    [Fact]
    public void The_reason_a_persons_date_is_not_worked_names_the_holiday_on_their_calendar()
    {
        var book = AnnWithForty();

        Assert.Equal("Christmas Day (additional)", book.NotWorkedBecause(Ann, new(2027, 12, 27)));
        Assert.Equal("not a working day", book.NotWorkedBecause(Ann, new(2027, 4, 10)));
        Assert.Null(book.NotWorkedBecause(Ann, new(2027, 4, 7)));
    }

    [Fact]
    public void A_full_day_request_with_no_working_days_is_rejected()
    {
        var result = AnnWithForty().Request("ann", new(2027, 4, 10), new(2027, 4, 11));

        Assert.Equal(Rejection.NoWorkingDays, Reject(result));
    }

    [Fact]
    public void A_request_overlapping_pending_leave_is_rejected_by_date()
    {
        var book = Accept(AnnWithForty().Request("ann", new(2027, 4, 5), new(2027, 4, 9)));

        Assert.Equal(Rejection.Overlap, Reject(book.Request("ann", new(2027, 4, 7), new(2027, 4, 7), partDayHours: 2m)));
        Assert.Equal(Rejection.Overlap, Reject(book.Request("ann", new(2027, 4, 9), new(2027, 4, 12))));
        Assert.IsType<Result<LeaveBook>.Accepted>(book.Request("ann", new(2027, 4, 12), new(2027, 4, 12)));
    }

    [Fact]
    public void A_request_beyond_the_negative_limit_is_rejected_and_pending_requests_count()
    {
        var carol = PersonId.New();
        var book = Calendars().WithEmployee(carol, "carol", new(2026, 1, 1)).WithOpening(carol, Today, 40m);
        book = Accept(book.Request("carol", new(2027, 3, 22), new(2027, 3, 26)));

        var result = book.Request("carol", new(2027, 3, 29), new(2027, 4, 2));

        Assert.Equal(Rejection.ExceedsLimit, Reject(result));
    }

    [Fact]
    public void Raising_the_negative_limit_allows_leave_in_advance()
    {
        var bob = PersonId.New();
        var book = Calendars().WithEmployee(bob, "bob", new(2027, 3, 1));
        Assert.Equal(Rejection.ExceedsLimit, Reject(book.Request("bob", new(2027, 3, 22), new(2027, 3, 26))));
        var annual = book.LeaveType(LeaveTypeCode.Annual)!;

        book = Accept(book.ChangeLeaveType(AdminOf(book), LeaveTypeCode.Annual, annual.Revision, annual.Settings with { NegativeLimit = Hours.Of(38m) }));

        Assert.IsType<Result<LeaveBook>.Accepted>(book.Request("bob", new(2027, 3, 22), new(2027, 3, 26)));
    }

    [Fact]
    public void An_inactive_leave_type_cannot_be_requested()
    {
        var book = AnnWithForty();
        var annual = book.LeaveType(LeaveTypeCode.Annual)!;
        book = Accept(book.ChangeLeaveType(AdminOf(book), LeaveTypeCode.Annual, annual.Revision, annual.Settings with { IsActive = false }));

        Assert.Equal(Rejection.LeaveTypeInactive, Reject(book.Request("ann", new(2027, 4, 5), new(2027, 4, 9))));
    }

    [Fact]
    public void Contractors_are_not_eligible_for_paid_leave()
    {
        var con = PersonId.New();
        var book = Calendars().WithEmployee(con, "con", new(2026, 1, 1), type: EmploymentType.Contractor);

        Assert.Equal(Rejection.NotEligible, Reject(book.Request("con", new(2027, 4, 5), new(2027, 4, 9))));
    }

    [Fact]
    public void A_login_with_no_linked_person_cannot_request()
    {
        Assert.Equal(Rejection.NotLinked, Reject(AnnWithForty().Request("stranger", new(2027, 4, 5), new(2027, 4, 9))));
    }

    [Fact]
    public void A_person_without_a_work_calendar_cannot_request()
    {
        var book = AnnWithForty().KnowWorkCalendar(Ann, new(2027, 1, 1), null);

        Assert.Equal(Rejection.NoWorkCalendar, Reject(book.Request("ann", new(2027, 4, 5), new(2027, 4, 9))));
    }

    [Fact]
    public void A_retired_calendar_blocks_new_requests()
    {
        var book = AnnWithForty().RetireCalendar(Aussie);

        Assert.Equal(Rejection.CalendarRetired, Reject(book.Request("ann", new(2027, 4, 5), new(2027, 4, 9))));
    }

    [Fact]
    public void Request_numbers_are_sequential()
    {
        var book = Accept(AnnWithForty().Request("ann", new(2027, 4, 5), new(2027, 4, 5)));

        book = Accept(book.Request("ann", new(2027, 4, 6), new(2027, 4, 6)));

        Assert.Equal(["LR-000001", "LR-000002"], book.RequestsOf(Ann).Select(r => r.Number));
    }
}
