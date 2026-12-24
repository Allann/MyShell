using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Company;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>AC-7: each change publishes its facts once, derived by comparing Leave before and after the change.</summary>
public class FactTests
{
    private static readonly PersonId Ann = PersonId.New(), Mia = PersonId.New();
    private static readonly DateOnly LongAgo = new(2026, 1, 1);

    private static LeaveBook Team() => Calendars()
        .WithEmployee(Ann, "ann", LongAgo).WithOpening(Ann, new(2027, 1, 1), 40m)
        .WithEmployee(Mia, "mia", LongAgo)
        .KnowReportingLine(Ann, LongAgo, [Mia]);

    private static IReadOnlyList<string> Types(LeaveBook before, LeaveBook after) => after.FactsSince(before).Select(f => f.Type).ToList();

    [Fact]
    public void Submitting_publishes_leave_requested_with_the_request()
    {
        var before = Team();

        var after = Accept(before.Request("ann", new(2027, 4, 5), new(2027, 4, 9)));

        var fact = Assert.Single(after.FactsSince(before));
        Assert.Equal("leave.requested", fact.Type);
        Assert.Equal("LR-000001", fact.Request!.Number);
        Assert.Equal(38m, fact.Request.Deduction.Value);
    }

    [Fact]
    public void Approving_publishes_leave_approved_and_the_changed_balance()
    {
        var before = Accept(Team().Request("ann", new(2027, 4, 5), new(2027, 4, 9)));
        var request = before.RequestsOf(Ann).Single();

        var after = Accept(before.Approve(As(before, "mia"), request.Id, request.Revision));

        Assert.Equal(["leave.approved", "leave.balanceChanged"], Types(before, after));
        var balance = after.FactsSince(before).Single(f => f.Type == "leave.balanceChanged").Balance!;
        Assert.Equal((Ann, LeaveTypeCode.Annual, 2m), (balance.Person, balance.Type, balance.Balance.Value));
    }

    [Fact]
    public void A_request_approved_on_submission_publishes_requested_then_approved()
    {
        var before = Team();
        var annual = before.LeaveType(LeaveTypeCode.Annual)!;
        before = Accept(before.ChangeLeaveType(AdminOf(before), LeaveTypeCode.Annual, annual.Revision, annual.Settings with { RequiresApproval = false }));

        var after = Accept(before.Request("ann", new(2027, 4, 5), new(2027, 4, 9)));

        Assert.Equal(["leave.requested", "leave.approved", "leave.balanceChanged"], Types(before, after));
    }

    [Fact]
    public void Declining_and_cancelling_publish_their_facts()
    {
        var requested = Accept(Team().Request("ann", new(2027, 4, 5), new(2027, 4, 9)));
        var request = requested.RequestsOf(Ann).Single();

        var declined = Accept(requested.Decline(As(requested, "mia"), request.Id, request.Revision, "Busy"));
        var cancelled = Accept(requested.Cancel(As(requested, "ann"), request.Id, request.Revision));

        Assert.Equal(["leave.declined"], Types(requested, declined));
        Assert.Equal(["leave.cancelled"], Types(requested, cancelled));
    }

    [Fact]
    public void A_change_that_alters_nothing_published_publishes_nothing()
    {
        var before = Team();

        var after = before.KnowReportingLine(Ann, Today, [Mia]);

        Assert.Empty(after.FactsSince(before));
    }

    [Fact]
    public void Approved_leave_cut_back_by_a_departure_is_published_again_with_a_later_version()
    {
        var requested = Accept(Team().Request("ann", new(2027, 4, 5), new(2027, 4, 9)));
        var request = requested.RequestsOf(Ann).Single();
        var before = Accept(requested.Approve(As(requested, "mia"), request.Id, request.Revision));

        var after = before.KnowPerson(Ann, "ann", [new EmploymentPeriod(EmploymentType.Employee, LongAgo, new(2027, 4, 7))]);

        var facts = after.FactsSince(before);
        Assert.Equal(["leave.approved", "leave.balanceChanged"], facts.Select(f => f.Type));
        Assert.Equal(new DateOnly(2027, 4, 7), facts[0].Request!.To);
        Assert.True(facts[0].Request!.Version > before.RequestsOf(Ann).Single().Revision.Value);
    }

    [Fact]
    public void Posting_accrual_publishes_one_balance_change_per_person_and_type()
    {
        var before = Team();

        var after = before.PostAccrual(Today);

        Assert.Equal(4, after.FactsSince(before).Count(f => f.Type == "leave.balanceChanged"));
    }
}
