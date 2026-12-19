using MyShell.LeaveDomain;
using Xunit;
using static Leave.Domain.Tests.Company;
using static Leave.Domain.Tests.Support;

namespace Leave.Domain.Tests;

/// <summary>AC-6 (approvers and the fallback) and AC-7 (requested → approved, declined or cancelled only).</summary>
public class ApprovalTests
{
    private static readonly PersonId Ann = PersonId.New(), Mia = PersonId.New(), Max = PersonId.New(), Harriet = PersonId.New(), Noel = PersonId.New();
    private static readonly DateOnly LongAgo = new(2026, 1, 1);

    /// <summary>Ann reports to Mia; Max is another manager; Noel has no manager; Harriet holds HR and has no manager.</summary>
    private static LeaveBook Team() => Calendars()
        .WithEmployee(Ann, "ann", LongAgo).WithOpening(Ann, new(2027, 1, 1), 40m)
        .WithEmployee(Mia, "mia", LongAgo).WithEmployee(Max, "max", LongAgo)
        .WithEmployee(Noel, "noel", LongAgo).WithOpening(Noel, new(2027, 1, 1), 40m)
        .WithEmployee(Harriet, "hr", LongAgo).WithOpening(Harriet, new(2027, 1, 1), 40m)
        .KnowDesignation(Harriet, Designation.Hr, LongAgo, true)
        .KnowReportingLine(Ann, LongAgo, [Mia])
        .KnowReportingLine(Harriet, LongAgo, []);

    private static (LeaveBook Book, LeaveRequest Request) Requested(LeaveBook book, string login = "ann", DateOnly? from = null, DateOnly? to = null)
    {
        book = Accept(book.Request(login, from ?? new(2027, 4, 5), to ?? new(2027, 4, 9)));
        return (book, book.RequestsOf(book.AccessFor(Subject(login), Admin, Today).Self!.Value).Last());
    }

    private static Result<LeaveBook> Approve(LeaveBook book, string login, LeaveRequest request) => book.Approve(As(book, login), request.Id, request.Revision);

    [Fact]
    public void The_approver_is_the_manager_in_the_reporting_line()
    {
        var (book, request) = Requested(Team());

        var approvers = book.ApproversOf(request.Id, Today);

        Assert.Equal([Mia], approvers.Managers);
        Assert.False(approvers.GoesToHr);
    }

    [Fact]
    public void Approving_posts_the_deduction_to_the_ledger_dated_the_start()
    {
        var (book, request) = Requested(Team());

        book = Accept(Approve(book, "mia", request));

        Assert.Equal(RequestStatus.Approved, book.Request(request.Id)!.Status);
        var deduction = Assert.Single(book.Ledger(Ann, LeaveTypeCode.Annual), e => e.Kind == LedgerEntryKind.Deduction);
        Assert.Equal(-38m, deduction.Amount.Value);
        Assert.Equal(new DateOnly(2027, 4, 5), deduction.Date);
        Assert.Equal(2m, book.Balance(Ann, LeaveTypeCode.Annual).Value);
    }

    [Fact]
    public void Any_one_manager_of_a_job_shared_position_may_approve()
    {
        var (book, request) = Requested(Team().KnowReportingLine(Ann, LongAgo, [Mia, Max]));

        book = Accept(Approve(book, "max", request));

        Assert.Equal(RequestStatus.Approved, book.Request(request.Id)!.Status);
    }

    [Fact]
    public void Someone_who_is_not_an_approver_cannot_approve_or_decline()
    {
        var (book, request) = Requested(Team());

        Assert.Equal(Rejection.Forbidden, Reject(Approve(book, "max", request)));
        Assert.Equal(Rejection.Forbidden, Reject(book.Decline(As(book, "hr"), request.Id, request.Revision, "No")));
    }

    [Fact]
    public void With_no_manager_the_request_goes_to_hr_administrators()
    {
        var (book, request) = Requested(Team(), "noel");

        Assert.True(book.ApproversOf(request.Id, Today).GoesToHr);
        book = Accept(Approve(book, "hr", request));
        Assert.Equal(RequestStatus.Approved, book.Request(request.Id)!.Status);
    }

    [Fact]
    public void Nobody_approves_their_own_request()
    {
        var selfManaged = Team().KnowReportingLine(Noel, LongAgo, [Noel]);
        var (book, request) = Requested(selfManaged, "noel");
        Assert.True(book.ApproversOf(request.Id, Today).GoesToHr);
        Assert.Equal(Rejection.Forbidden, Reject(Approve(book, "noel", request)));

        var (hrBook, hrRequest) = Requested(Team(), "hr");
        Assert.Equal(Rejection.Forbidden, Reject(Approve(hrBook, "hr", hrRequest)));
    }

    [Fact]
    public void When_the_manager_changes_a_pending_request_moves_to_the_new_approver()
    {
        var (book, request) = Requested(Team());

        book = book.KnowReportingLine(Ann, Today, [Max]);

        Assert.Equal([Max], book.ApproversOf(request.Id, Today).Managers);
        Assert.Equal(Rejection.Forbidden, Reject(Approve(book, "mia", request)));
        Assert.IsType<Result<LeaveBook>.Accepted>(Approve(book, "max", request));
    }

    [Fact]
    public void The_approval_queue_lists_what_the_viewer_may_approve()
    {
        var (book, annRequest) = Requested(Team());
        (book, var noelRequest) = Requested(book, "noel");

        Assert.Equal([annRequest.Id], book.ApprovalQueue(As(book, "mia")).Select(r => r.Id));
        Assert.Equal([noelRequest.Id], book.ApprovalQueue(As(book, "hr")).Select(r => r.Id));
        Assert.Empty(book.ApprovalQueue(As(book, "ann")));
    }

    [Fact]
    public void Declining_needs_a_reason_and_deducts_nothing()
    {
        var (book, request) = Requested(Team());

        Assert.Equal(Rejection.ReasonRequired, Reject(book.Decline(As(book, "mia"), request.Id, request.Revision, "")));
        book = Accept(book.Decline(As(book, "mia"), request.Id, request.Revision, "Busy week"));

        Assert.Equal(RequestStatus.Declined, book.Request(request.Id)!.Status);
        Assert.Equal("Busy week", book.Request(request.Id)!.DeclineReason);
        Assert.Equal(40m, book.Balance(Ann, LeaveTypeCode.Annual).Value);
    }

    [Fact]
    public void A_decided_request_cannot_be_approved_or_declined_again()
    {
        var (book, request) = Requested(Team());
        book = Accept(book.Decline(As(book, "mia"), request.Id, request.Revision, "Busy week"));
        var declined = book.Request(request.Id)!;

        Assert.Equal(Rejection.RequestNotOpen, Reject(Approve(book, "mia", declined)));
        Assert.Equal(Rejection.RequestNotOpen, Reject(book.Cancel(As(book, "ann"), declined.Id, declined.Revision)));
    }

    [Fact]
    public void An_approval_based_on_an_old_revision_is_rejected()
    {
        var (book, request) = Requested(Team());
        book = Accept(Approve(book, "mia", request));

        Assert.Equal(Rejection.StaleRevision, Reject(book.Cancel(As(book, "ann"), request.Id, request.Revision)));
    }

    [Fact]
    public void The_limit_is_checked_again_at_approval()
    {
        var (book, request) = Requested(Team());
        book = Accept(book.AdjustBalance(As(book, "hr"), Ann, LeaveTypeCode.Annual, Today, Hours.Of(-60m), "Correction"));

        Assert.Equal(Rejection.ExceedsLimit, Reject(Approve(book, "mia", request)));
    }

    [Fact]
    public void The_requester_cancels_a_pending_request()
    {
        var (book, request) = Requested(Team());

        book = Accept(book.Cancel(As(book, "ann"), request.Id, request.Revision));

        Assert.Equal(RequestStatus.Cancelled, book.Request(request.Id)!.Status);
    }

    [Fact]
    public void Cancelling_approved_leave_that_has_not_started_reverses_its_deduction()
    {
        var (book, request) = Requested(Team());
        book = Accept(Approve(book, "mia", request));
        var approved = book.Request(request.Id)!;

        book = Accept(book.Cancel(As(book, "ann"), approved.Id, approved.Revision));

        Assert.Equal(RequestStatus.Cancelled, book.Request(request.Id)!.Status);
        Assert.Single(book.Ledger(Ann, LeaveTypeCode.Annual), e => e.Kind == LedgerEntryKind.Reversal && e.Amount.Value == 38m);
        Assert.Equal(40m, book.Balance(Ann, LeaveTypeCode.Annual).Value);
    }

    [Fact]
    public void Only_hr_administrators_cancel_leave_that_has_started_or_someone_elses_request()
    {
        var (book, request) = Requested(Team(), from: new(2027, 3, 15), to: new(2027, 3, 16));
        book = Accept(Approve(book, "mia", request));
        var started = book.Request(request.Id)!;

        Assert.Equal(Rejection.Forbidden, Reject(book.Cancel(As(book, "ann"), started.Id, started.Revision)));
        Assert.Equal(Rejection.Forbidden, Reject(book.Cancel(As(book, "mia"), started.Id, started.Revision)));
        Assert.IsType<Result<LeaveBook>.Accepted>(book.Cancel(As(book, "hr"), started.Id, started.Revision));
    }

    [Fact]
    public void A_type_that_needs_no_approval_is_approved_on_submission()
    {
        var book = Team();
        var annual = book.LeaveType(LeaveTypeCode.Annual)!;
        book = Accept(book.ChangeLeaveType(As(book, "hr"), LeaveTypeCode.Annual, annual.Revision, annual.Settings with { RequiresApproval = false }));

        var (approvedBook, request) = Requested(book);

        Assert.Equal(RequestStatus.Approved, request.Status);
        Assert.Equal(2m, approvedBook.Balance(Ann, LeaveTypeCode.Annual).Value);
    }
}
