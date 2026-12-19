using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>AC-2: leave types are configured by HR administrators with revision checks.</summary>
public class LeaveTypeTests
{
    private static LeaveTypeSettings Settings(string name = "Annual leave", decimal rate = 160m, decimal limit = 38m, bool active = true) =>
        new(Name.Parse(name)!.Value, rate, Hours.Of(limit), RequiresApproval: true, active);

    [Fact]
    public void Slice_one_starts_with_paid_annual_and_personal_carers_leave_at_the_nes_rates()
    {
        var types = LeaveBook.Empty.LeaveTypes;

        Assert.Collection(types,
            annual =>
            {
                Assert.Equal("ANNUAL", annual.Code.Value);
                Assert.Equal(152m, annual.Settings.AnnualRateAtFullTime);
                Assert.Equal(0m, annual.Settings.NegativeLimit.Value);
                Assert.True(annual.Settings.IsActive);
            },
            personal =>
            {
                Assert.Equal("PERSONAL", personal.Code.Value);
                Assert.Equal(76m, personal.Settings.AnnualRateAtFullTime);
                Assert.Equal(0m, personal.Settings.NegativeLimit.Value);
            });
    }

    [Fact]
    public void An_hr_administrator_changes_a_type_and_its_revision_moves_on()
    {
        var book = LeaveBook.Empty;

        book = Accept(book.ChangeLeaveType(AdminOf(book), LeaveTypeCode.Annual, Revision.Initial, Settings()));

        var annual = book.LeaveType(LeaveTypeCode.Annual)!;
        Assert.Equal(160m, annual.Settings.AnnualRateAtFullTime);
        Assert.Equal(38m, annual.Settings.NegativeLimit.Value);
        Assert.Equal(Revision.Initial.Next(), annual.Revision);
    }

    [Fact]
    public void A_change_based_on_an_old_revision_is_rejected()
    {
        var book = LeaveBook.Empty;
        book = Accept(book.ChangeLeaveType(AdminOf(book), LeaveTypeCode.Annual, Revision.Initial, Settings()));

        var result = book.ChangeLeaveType(AdminOf(book), LeaveTypeCode.Annual, Revision.Initial, Settings(rate: 140m));

        Assert.Equal(Rejection.StaleRevision, Reject(result));
    }

    [Fact]
    public void Only_hr_administrators_configure_leave_types()
    {
        var book = WithHr(out _);

        var result = book.ChangeLeaveType(As(book, "someone"), LeaveTypeCode.Annual, Revision.Initial, Settings());

        Assert.Equal(Rejection.Forbidden, Reject(result));
    }

    [Fact]
    public void A_negative_rate_or_limit_is_rejected()
    {
        var book = LeaveBook.Empty;

        Assert.Equal(Rejection.InvalidLeaveType, Reject(book.ChangeLeaveType(AdminOf(book), LeaveTypeCode.Annual, Revision.Initial, Settings(rate: -1m))));
        Assert.Equal(Rejection.InvalidLeaveType, Reject(book.ChangeLeaveType(AdminOf(book), LeaveTypeCode.Annual, Revision.Initial, Settings(limit: -1m))));
    }

    [Fact]
    public void An_unknown_type_is_rejected()
    {
        var book = LeaveBook.Empty;

        var result = book.ChangeLeaveType(AdminOf(book), LeaveTypeCode.Parse("LSL")!.Value, Revision.Initial, Settings());

        Assert.Equal(Rejection.UnknownLeaveType, Reject(result));
    }
}
