using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>AC-3 and the accrual-posting decision: balances are ledgers of opening balances, monthly accrual, corrections and adjustments.</summary>
public class LedgerTests
{
    private static readonly PersonId Ann = PersonId.New();
    private static readonly DateOnly TrackingStart = new(2027, 1, 1);
    private static readonly Placement FullTime = new(PlacementId.New(), Ann, 1.0m, IsSubstantive: true, new(2026, 1, 1));

    private static LeaveBook FullTimeAnn(DateOnly? start = null, EmploymentType type = EmploymentType.Employee) =>
        LeaveBook.Empty
            .KnowPerson(Ann, "Ann Lee", [new EmploymentPeriod(type, start ?? new(2026, 1, 1), null)])
            .KnowPlacement(FullTime);

    private static LeaveBook WithOpening(LeaveBook book, decimal hours = 40m) =>
        Accept(book.RecordOpeningBalance(AdminOf(book), Ann, LeaveTypeCode.Annual, TrackingStart, Hours.Of(hours)));

    [Fact]
    public void An_opening_balance_is_one_ledger_entry_and_the_balance_is_its_amount()
    {
        var book = WithOpening(FullTimeAnn());

        var entry = Assert.Single(book.Ledger(Ann, LeaveTypeCode.Annual));
        Assert.Equal(LedgerEntryKind.Opening, entry.Kind);
        Assert.Equal(TrackingStart, entry.Date);
        Assert.Equal(40m, book.Balance(Ann, LeaveTypeCode.Annual).Value);
    }

    [Fact]
    public void A_second_opening_balance_for_the_same_type_is_rejected()
    {
        var book = WithOpening(FullTimeAnn());

        var result = book.RecordOpeningBalance(AdminOf(book), Ann, LeaveTypeCode.Annual, TrackingStart, Hours.Of(10m));

        Assert.Equal(Rejection.OpeningBalanceExists, Reject(result));
    }

    [Fact]
    public void An_opening_balance_for_a_person_Leave_does_not_know_is_rejected()
    {
        var book = FullTimeAnn();

        var result = book.RecordOpeningBalance(AdminOf(book), PersonId.New(), LeaveTypeCode.Annual, TrackingStart, Hours.Of(1m));

        Assert.Equal(Rejection.UnknownPerson, Reject(result));
    }

    [Fact]
    public void An_adjustment_to_an_unknown_leave_type_is_rejected()
    {
        var book = FullTimeAnn();

        var result = book.AdjustBalance(AdminOf(book), Ann, LeaveTypeCode.Parse("LSL")!.Value, Today, Hours.Of(1m), "Because");

        Assert.Equal(Rejection.UnknownLeaveType, Reject(result));
    }

    [Fact]
    public void Only_hr_administrators_record_opening_balances_and_adjustments()
    {
        var book = FullTimeAnn().KnowLogin(Subject("hr"), PersonId.New());
        book = book.KnowDesignation(book.AccessFor(Subject("hr"), Admin, Today).Self!.Value, Designation.Hr, Today.AddYears(-1), true);

        Assert.Equal(Rejection.Forbidden, Reject(book.RecordOpeningBalance(As(book, "ann"), Ann, LeaveTypeCode.Annual, TrackingStart, Hours.Of(1m))));
        Assert.Equal(Rejection.Forbidden, Reject(book.AdjustBalance(As(book, "ann"), Ann, LeaveTypeCode.Annual, Today, Hours.Of(1m), "Because")));
    }

    [Fact]
    public void An_adjustment_needs_a_reason_and_is_added_to_the_balance()
    {
        var book = WithOpening(FullTimeAnn());

        Assert.Equal(Rejection.ReasonRequired, Reject(book.AdjustBalance(AdminOf(book), Ann, LeaveTypeCode.Annual, Today, Hours.Of(-7.6m), " ")));
        book = Accept(book.AdjustBalance(AdminOf(book), Ann, LeaveTypeCode.Annual, Today, Hours.Of(-7.6m), "Leave taken before tracking"));

        Assert.Equal(32.4m, book.Balance(Ann, LeaveTypeCode.Annual).Value);
        Assert.Equal("Leave taken before tracking", book.Ledger(Ann, LeaveTypeCode.Annual).Last().Reason);
    }

    [Fact]
    public void Accrual_is_posted_once_per_ended_month_from_the_tracking_start()
    {
        var book = WithOpening(FullTimeAnn());

        book = book.PostAccrual(Today);

        var accruals = book.Ledger(Ann, LeaveTypeCode.Annual).Where(e => e.Kind == LedgerEntryKind.Accrual).ToList();
        Assert.Equal([12.9096m, 11.6603m], accruals.Select(e => e.Amount.Value));
        Assert.Equal([new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 28)], accruals.Select(e => e.Date));
        Assert.Equal(64.5699m, book.Balance(Ann, LeaveTypeCode.Annual).Value);
    }

    [Fact]
    public void Posting_again_adds_nothing()
    {
        var book = WithOpening(FullTimeAnn()).PostAccrual(Today);
        var count = book.Ledger(Ann, LeaveTypeCode.Annual).Count;

        book = book.PostAccrual(Today);

        Assert.Equal(count, book.Ledger(Ann, LeaveTypeCode.Annual).Count);
    }

    [Fact]
    public void Without_an_opening_balance_accrual_starts_at_the_employment_start()
    {
        var book = FullTimeAnn(start: new(2027, 1, 10));

        book = book.PostAccrual(Today);

        Assert.Equal(20.8219m, book.Balance(Ann, LeaveTypeCode.Annual).Value);
    }

    [Fact]
    public void Contractors_accrue_nothing()
    {
        var book = FullTimeAnn(type: EmploymentType.Contractor);

        book = book.PostAccrual(Today);

        Assert.Empty(book.Ledger(Ann, LeaveTypeCode.Annual));
    }

    [Fact]
    public void A_change_reaching_into_a_posted_month_adds_a_correcting_entry_with_a_reason()
    {
        var book = WithOpening(FullTimeAnn()).PostAccrual(Today);
        book = book
            .KnowPlacement(FullTime with { End = new(2027, 1, 31) })
            .KnowPlacement(new Placement(PlacementId.New(), Ann, 0.6m, IsSubstantive: true, new(2027, 2, 1)));

        book = book.PostAccrual(Today);

        var correction = Assert.Single(book.Ledger(Ann, LeaveTypeCode.Annual), e => e.Kind == LedgerEntryKind.Correction);
        Assert.Equal(-4.6641m, correction.Amount.Value);
        Assert.False(string.IsNullOrWhiteSpace(correction.Reason));
        Assert.Equal(59.9058m, book.Balance(Ann, LeaveTypeCode.Annual).Value);
    }

    [Fact]
    public void The_balance_always_equals_the_sum_of_the_ledger()
    {
        var book = WithOpening(FullTimeAnn()).PostAccrual(Today);
        book = Accept(book.AdjustBalance(AdminOf(book), Ann, LeaveTypeCode.Annual, Today, Hours.Of(3.25m), "Correction"));

        Assert.Equal(book.Ledger(Ann, LeaveTypeCode.Annual).Sum(e => e.Amount.Value), book.Balance(Ann, LeaveTypeCode.Annual).Value);
    }
}
