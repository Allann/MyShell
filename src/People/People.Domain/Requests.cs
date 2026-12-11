namespace MyShell.PeopleDomain;

public enum RequestState { Pending, Approved, Declined, Withdrawn }

/// <summary>What a new-person request proposes: the person's record, the employment type and start date, and a note.</summary>
public sealed record NewPerson(PersonDetails Details, EmploymentType Type, DateOnly Start, string? Note = null);

/// <summary>A request as stored and shown: the submitted values are kept even when HR corrects them on approval.</summary>
public sealed record RequestView(
    RequestId Id,
    NewPerson Submitted,
    LoginSubject Requester,
    DateTimeOffset SubmittedAt,
    RequestState State,
    string? Reason = null,
    PersonId? Person = null);

/// <summary>
/// New-person requests (AC-3b, AC-3c): anyone signed in may ask, HR approves or declines, and only the requester may
/// withdraw a pending request. Requests publish nothing; they are not people.
/// </summary>
public sealed partial class PeopleDirectory
{
    public Result<PeopleDirectory> SubmitRequest(Access access, RequestId id, NewPerson request, DateTimeOffset now)
    {
        if (access.Subject is not { } requester) return Rejected(Rejection.Forbidden);
        if (request.Details.DateOfBirth > access.Today) return Rejected(Rejection.FutureDateOfBirth);
        return Accepted(new(state with { Requests = state.Requests.SetItem(id, new RequestView(id, request, requester, now, RequestState.Pending)) }));
    }

    public Result<PeopleDirectory> WithdrawRequest(Access access, RequestId id) =>
        Decide(id, r => r.Requester == access.Subject, r => Accepted(WithRequest(r with { State = RequestState.Withdrawn })));

    public Result<PeopleDirectory> DeclineRequest(Access access, RequestId id, string reason) =>
        Decide(id, _ => access.HasHrRights, r => Accepted(WithRequest(r with { State = RequestState.Declined, Reason = reason.Trim() })));

    /// <summary>HR approves by creating a new person from the request, or from <paramref name="corrected"/> values.</summary>
    public Result<PeopleDirectory> ApproveAsNewPerson(Access access, RequestId id, PersonId person, NewPerson? corrected = null) =>
        Decide(id, _ => access.HasHrRights, r =>
        {
            var approved = corrected ?? r.Submitted;
            return Then(Register(person, approved.Details, approved.Type, approved.Start, access.Today),
                d => d.WithRequest(r with { State = RequestState.Approved, Person = person }));
        });

    /// <summary>HR approves by re-hiring an existing departed person with the request's (or the corrected) type and start date.</summary>
    public Result<PeopleDirectory> ApproveAsRehire(Access access, RequestId id, PersonId person, Revision expected, NewPerson? corrected = null) =>
        Decide(id, _ => access.HasHrRights, r =>
        {
            var approved = corrected ?? r.Submitted;
            return Then(Rehire(access, person, expected, approved.Type, approved.Start),
                d => d.WithRequest(r with { State = RequestState.Approved, Person = person }));
        });

    /// <summary>HR sees every request; anyone else sees only their own; most recent first.</summary>
    public IReadOnlyList<RequestView> Requests(Access access) =>
        [.. state.Requests.Values.Where(r => access.HasHrRights || r.Requester == access.Subject).OrderByDescending(r => r.SubmittedAt)];

    /// <summary>
    /// For HR approving a request: people who are likely the same person (AC-3c). Matches people who are not deleted on the same
    /// legal given and family names with the same date of birth, or on a shared work or personal email.
    /// </summary>
    public IReadOnlyList<PersonView> LikelyDuplicates(Access access, PersonDetails details)
    {
        if (!access.HasHrRights) return [];
        Email[] emails = [.. new[] { details.WorkEmail, details.PersonalEmail }.OfType<Email>()];
        return [.. people.Values
            .Where(p => !p.Deleted)
            .Where(p =>
                (details.DateOfBirth is { } born && p.Details.DateOfBirth == born
                    && p.Details.LegalGivenNames.Matches(details.LegalGivenNames) && p.Details.FamilyName.Matches(details.FamilyName))
                || new[] { p.Details.WorkEmail, p.Details.PersonalEmail }.OfType<Email>().Any(theirs => emails.Any(e => e.Matches(theirs))))
            .OrderBy(p => p.Details.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(p => View(access, p))];
    }

    /// <summary>Acts on a pending request that <paramref name="allowed"/> lets the viewer decide.</summary>
    private Result<PeopleDirectory> Decide(RequestId id, Func<RequestView, bool> allowed, Func<RequestView, Result<PeopleDirectory>> decide)
    {
        if (!state.Requests.TryGetValue(id, out var request)) return Rejected(Rejection.UnknownRequest);
        if (!allowed(request)) return Rejected(Rejection.Forbidden);
        return request.State == RequestState.Pending ? decide(request) : Rejected(Rejection.RequestNotPending);
    }

    private PeopleDirectory WithRequest(RequestView request) => new(state with { Requests = state.Requests.SetItem(request.Id, request) });

    private static Result<PeopleDirectory> Then(Result<PeopleDirectory> result, Func<PeopleDirectory, PeopleDirectory> next) =>
        result is Result<PeopleDirectory>.Accepted { Value: var directory } ? Accepted(next(directory)) : result;
}
