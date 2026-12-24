namespace MyShell.LeaveDomain;

/// <summary>A request as Leave publishes it. <paramref name="Version"/> grows with every change, so consumers apply the latest.</summary>
public sealed record PublishedRequest(RequestId Id, long Version, string Number, PersonId Person, LeaveTypeCode Type, DateOnly From, DateOnly To, Hours? PartDayHours, Hours Deduction, RequestStatus Status);

/// <summary>A person's balance for a leave type after a change to its ledger.</summary>
public sealed record PublishedBalance(PersonId Person, LeaveTypeCode Type, Hours Balance);

/// <summary>
/// A published fact: <c>leave.requested</c>, <c>leave.approved</c>, <c>leave.declined</c> and <c>leave.cancelled</c> carry the
/// request; <c>leave.balanceChanged</c> carries the new balance.
/// </summary>
public sealed record LeaveFact(string Type, PublishedRequest? Request = null, PublishedBalance? Balance = null);

public sealed partial class LeaveBook
{
    /// <summary>
    /// The facts that turn a consumer's copy of <paramref name="before"/> into this book: one per changed request, in request-number
    /// order (a request approved on submission publishes requested, then approved; approved leave recalculated later is published
    /// as approved again), then one balance change per changed ledger. Changes to anything unpublished publish nothing.
    /// </summary>
    public IReadOnlyList<LeaveFact> FactsSince(LeaveBook before)
    {
        var facts = new List<LeaveFact>();
        foreach (var request in state.Requests.Values.OrderBy(r => r.Number, StringComparer.Ordinal))
        {
            var old = before.Request(request.Id);
            if (old == request) continue;
            if (old is null) facts.Add(new("leave.requested", Published(request with { Status = RequestStatus.Requested })));
            if (request.Status == RequestStatus.Requested) continue;
            if (old?.Status == request.Status && request.Status != RequestStatus.Approved) continue;
            facts.Add(new($"leave.{request.Status.ToString().ToLowerInvariant()}", Published(request)));
        }
        foreach (var (key, ledger) in state.Ledgers.OrderBy(l => l.Key.Person.Value).ThenBy(l => l.Key.Type.Value, StringComparer.Ordinal))
            if (ledger.Count != before.state.Ledgers.GetValueOrDefault(key, []).Count)
                facts.Add(new("leave.balanceChanged", Balance: new(key.Person, key.Type, Balance(key.Person, key.Type))));
        return facts;
    }

    private static PublishedRequest Published(LeaveRequest r) => new(r.Id, r.Revision.Value, r.Number, r.Person, r.Type, r.From, r.To, r.PartDayHours, r.Deduction, r.Status);
}
