using System.Collections.Immutable;

namespace MyShell.LeaveDomain;

/// <summary>Who may decide a request: the requester's managers, or HR administrators when there is none (AC-6).</summary>
public sealed record Approvers(IReadOnlyList<PersonId> Managers, bool GoesToHr);

public sealed partial class LeaveBook
{
    /// <summary>Applies Organisation's <c>reportingLine.changed</c>: from <paramref name="effective"/>, <paramref name="person"/> is managed by <paramref name="managers"/>.</summary>
    public LeaveBook KnowReportingLine(PersonId person, DateOnly effective, IEnumerable<PersonId> managers) =>
        new(state with { ReportingLines = state.ReportingLines.SetItem(person, Timeline.Set(state.ReportingLines.GetValueOrDefault(person), effective, managers.Distinct().ToImmutableList())) });

    /// <summary>
    /// The approvers as at <paramref name="today"/>: the requester's managers from the replicated reporting line, any one of whom
    /// may approve, never the requester. With no manager left, the request goes to HR administrators. A pending request
    /// follows a change of manager because approvers are worked out when asked.
    /// </summary>
    public Approvers ApproversOf(RequestId id, DateOnly today)
    {
        if (Request(id) is not { } request) return new([], false);
        var managers = (Timeline.At(state.ReportingLines.GetValueOrDefault(request.Person), today) ?? []).Where(m => m != request.Person).ToList();
        return new(managers, managers.Count == 0);
    }

    /// <summary>The manager's queue: pending requests the viewer may approve, including HR's fallback requests.</summary>
    public IReadOnlyList<LeaveRequest> ApprovalQueue(Access access) =>
        state.Requests.Values.Where(r => r.Status == RequestStatus.Requested && MayDecide(access, r)).OrderBy(r => r.From).ThenBy(r => r.Number, StringComparer.Ordinal).ToList();

    /// <summary>An approver approves a pending request; its deduction is posted at once, dated the leave's start, if still within the limit.</summary>
    public Result<LeaveBook> Approve(Access access, RequestId id, Revision revision)
    {
        if (CheckPending(access, id, revision) is { } rejection) return Rejected(rejection);
        var request = state.Requests[id];
        if (ProjectedBalance(request.Person, request.Type, request.From).Value < -state.LeaveTypes[request.Type].Settings.NegativeLimit.Value) return Rejected(Rejection.ExceedsLimit);
        return Accepted(Approved(state, request));
    }

    /// <summary>An approver declines a pending request, giving a reason. Nothing is deducted.</summary>
    public Result<LeaveBook> Decline(Access access, RequestId id, Revision revision, string? reason)
    {
        if (CheckPending(access, id, revision) is { } rejection) return Rejected(rejection);
        if (string.IsNullOrWhiteSpace(reason)) return Rejected(Rejection.ReasonRequired);
        var request = state.Requests[id];
        return Accepted(state with { Requests = state.Requests.SetItem(id, request with { Status = RequestStatus.Declined, DeclineReason = reason.Trim(), Revision = request.Revision.Next() }) });
    }

    /// <summary>
    /// The requester cancels their pending request or approved leave that has not started; an HR administrator cancels any open request.
    /// Cancelling approved leave reverses its deduction.
    /// </summary>
    public Result<LeaveBook> Cancel(Access access, RequestId id, Revision revision)
    {
        if (Request(id) is not { } request) return Rejected(Rejection.UnknownRequest);
        if (request.Revision != revision) return Rejected(Rejection.StaleRevision);
        if (!request.IsOpen) return Rejected(Rejection.RequestNotOpen);
        var isRequester = access.Self == request.Person && (request.Status == RequestStatus.Requested || request.From > access.Today);
        if (!isRequester && !access.IsHrAdministrator) return Rejected(Rejection.Forbidden);
        return Accepted(Cancelled(state, request));
    }

    private static State Approved(State current, LeaveRequest request) =>
        Append(current with { Requests = current.Requests.SetItem(request.Id, request with { Status = RequestStatus.Approved, Revision = request.Revision.Next() }) },
            request.Person, request.Type, new(LedgerEntryKind.Deduction, request.From, Hours.Zero - request.Deduction, request.Number));

    private static State Cancelled(State current, LeaveRequest request)
    {
        var next = current with { Requests = current.Requests.SetItem(request.Id, request with { Status = RequestStatus.Cancelled, Revision = request.Revision.Next() }) };
        return request.Status == RequestStatus.Approved
            ? Append(next, request.Person, request.Type, new(LedgerEntryKind.Reversal, request.From, request.Deduction, $"{request.Number} cancelled"))
            : next;
    }

    private Rejection? CheckPending(Access access, RequestId id, Revision revision) =>
        Request(id) is not { } request ? Rejection.UnknownRequest
        : request.Revision != revision ? Rejection.StaleRevision
        : request.Status != RequestStatus.Requested ? Rejection.RequestNotOpen
        : !MayDecide(access, request) ? Rejection.Forbidden
        : null;

    private bool MayDecide(Access access, LeaveRequest request)
    {
        if (access.Self == request.Person) return false;
        var approvers = ApproversOf(request.Id, access.Today);
        return access.Self is { } self && approvers.Managers.Contains(self) || approvers.GoesToHr && access.IsHrAdministrator;
    }
}
