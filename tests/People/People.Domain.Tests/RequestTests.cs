using MyShell.PeopleDomain;
using Xunit;
using static People.Domain.Tests.Support;

namespace People.Domain.Tests;

public class RequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 30, 0, TimeSpan.FromHours(10));

    private static NewPerson Proposed(string given = "Nina", string family = "Novak", string? workEmail = null, DateOnly? dateOfBirth = null) =>
        new(Details(given, family, workEmail, dateOfBirth), EmploymentType.Employee, Today.AddDays(14), "Starts in the data team");

    /// <summary>HR exists; "rita" and "sam" are ordinary linked users.</summary>
    private static PeopleDirectory Setup() => WithHr(out _).WithPerson(PersonId.New(), "Rita", "Ray", "rita").WithPerson(PersonId.New(), "Sam", "Soo", "sam");

    private static PeopleDirectory Submitted(out RequestId id, NewPerson? request = null)
    {
        var directory = Setup();
        id = RequestId.New();
        return Accept(directory.SubmitRequest(As(directory, "rita"), id, request ?? Proposed(), Now));
    }

    [Fact]
    public void Anyone_signed_in_can_submit_a_request_that_starts_pending_and_creates_no_person()
    {
        var directory = Submitted(out var id);

        var request = Assert.Single(directory.Requests(As(directory, "rita")));
        Assert.Equal(new RequestView(id, Proposed(), Subject("rita"), Now, RequestState.Pending), request with { Submitted = Proposed() });
        Assert.Equal("Nina Novak", request.Submitted.Details.DisplayName);
        Assert.Empty(directory.Search(As(directory, "hr"), "nina", null).Items);
    }

    [Fact]
    public void Someone_with_no_login_cannot_submit()
    {
        var directory = Setup();

        Assert.Equal(Rejection.Forbidden, Reject(directory.SubmitRequest(directory.AccessFor(null, null, Today), RequestId.New(), Proposed(), Now)));
    }

    [Fact]
    public void HR_sees_the_whole_queue_requesters_their_own_and_others_none()
    {
        var directory = Submitted(out _);
        directory = Accept(directory.SubmitRequest(As(directory, "sam"), RequestId.New(), Proposed("Omar", "Odu"), Now.AddMinutes(5)));

        Assert.Equal(["Omar Odu", "Nina Novak"], directory.Requests(As(directory, "hr")).Select(r => r.Submitted.Details.DisplayName));
        Assert.Equal(["Nina Novak"], directory.Requests(As(directory, "rita")).Select(r => r.Submitted.Details.DisplayName));
        Assert.Empty(directory.Requests(As(directory, "stranger")));
    }

    [Fact]
    public void Approving_creates_the_person_with_the_next_employee_number_and_records_who_it_became()
    {
        var directory = Submitted(out var id);
        var nina = PersonId.New();

        directory = Accept(directory.ApproveAsNewPerson(As(directory, "hr"), id, nina));

        var person = directory.Profile(As(directory, "hr"), nina)!;
        Assert.Equal("Nina Novak", person.DisplayName);
        Assert.Equal("E000004", person.EmployeeNumber.Value);
        Assert.Equal(Status.Pending, person.Profile!.Status);
        Assert.Equal(Today.AddDays(14), person.Profile.Start);
        var request = Assert.Single(directory.Requests(As(directory, "rita")));
        Assert.Equal(RequestState.Approved, request.State);
        Assert.Equal(nina, request.Person);
    }

    [Fact]
    public void HR_can_correct_a_request_on_approval_and_the_request_keeps_the_submitted_values()
    {
        var directory = Submitted(out var id);
        var nina = PersonId.New();
        var corrected = Proposed("Nina", "Nowak") with { Type = EmploymentType.Contractor, Start = Today.AddDays(21) };

        directory = Accept(directory.ApproveAsNewPerson(As(directory, "hr"), id, nina, corrected));

        var person = directory.Profile(As(directory, "hr"), nina)!;
        Assert.Equal("Nina Nowak", person.DisplayName);
        Assert.Equal(EmploymentType.Contractor, person.Profile!.EmploymentType);
        Assert.Equal(Today.AddDays(21), person.Profile.Start);
        Assert.Equal("Nina Novak", directory.Requests(As(directory, "hr")).Single().Submitted.Details.DisplayName);
    }

    [Fact]
    public void Approval_applies_the_same_rules_as_creating_a_person()
    {
        var directory = Setup().WithPerson(PersonId.New(), "Ann", "Lee", workEmail: "nina@example.com");
        var id = RequestId.New();
        directory = Accept(directory.SubmitRequest(As(directory, "rita"), id, Proposed(workEmail: "nina@example.com"), Now));

        Assert.Equal(Rejection.DuplicateWorkEmail, Reject(directory.ApproveAsNewPerson(As(directory, "hr"), id, PersonId.New())));
        Assert.Equal(RequestState.Pending, directory.Requests(As(directory, "hr")).Single(r => r.Id == id).State);
    }

    [Fact]
    public void Only_HR_can_approve_or_decline()
    {
        var directory = Submitted(out var id);

        Assert.Equal(Rejection.Forbidden, Reject(directory.ApproveAsNewPerson(As(directory, "rita"), id, PersonId.New())));
        Assert.Equal(Rejection.Forbidden, Reject(directory.DeclineRequest(As(directory, "rita"), id, "No")));
    }

    [Fact]
    public void Declining_records_the_reason_and_creates_no_person()
    {
        var directory = Submitted(out var id);

        directory = Accept(directory.DeclineRequest(As(directory, "hr"), id, "Position not funded"));

        var request = Assert.Single(directory.Requests(As(directory, "rita")));
        Assert.Equal(RequestState.Declined, request.State);
        Assert.Equal("Position not funded", request.Reason);
        Assert.Empty(directory.Search(As(directory, "hr"), "nina", null).Items);
    }

    [Fact]
    public void Only_the_requester_can_withdraw_and_only_while_pending()
    {
        var directory = Submitted(out var id);

        Assert.Equal(Rejection.Forbidden, Reject(directory.WithdrawRequest(As(directory, "sam"), id)));
        Assert.Equal(Rejection.Forbidden, Reject(directory.WithdrawRequest(As(directory, "hr"), id)));
        directory = Accept(directory.WithdrawRequest(As(directory, "rita"), id));
        Assert.Equal(RequestState.Withdrawn, directory.Requests(As(directory, "rita")).Single().State);
        Assert.Equal(Rejection.UnknownRequest, Reject(directory.WithdrawRequest(As(directory, "rita"), RequestId.New())));
    }

    [Fact]
    public void Every_state_after_pending_is_final()
    {
        var directory = Submitted(out var id);
        directory = Accept(directory.DeclineRequest(As(directory, "hr"), id, "Duplicate"));

        Assert.Equal(Rejection.RequestNotPending, Reject(directory.ApproveAsNewPerson(As(directory, "hr"), id, PersonId.New())));
        Assert.Equal(Rejection.RequestNotPending, Reject(directory.DeclineRequest(As(directory, "hr"), id, "Again")));
        Assert.Equal(Rejection.RequestNotPending, Reject(directory.WithdrawRequest(As(directory, "rita"), id)));
    }
}

public class DuplicateAndRehireTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 30, 0, TimeSpan.FromHours(10));
    private static readonly DateOnly Born = new(1985, 3, 4);

    /// <summary>Dan Doyle left six months ago; Eve Eng is active.</summary>
    private static PeopleDirectory Setup(out PersonId dan, out PersonId eve)
    {
        dan = PersonId.New();
        eve = PersonId.New();
        var directory = WithHr(out _).WithPerson(PersonId.New(), "Rita", "Ray", "rita");
        directory = Accept(directory.CreatePerson(As(directory, "hr"), dan, Details("Daniel James", "Doyle", "dan@example.com", Born, preferred: "Dan", personalEmail: "dan@home.example"),
            EmploymentType.Employee, Today.AddYears(-3)));
        directory = Accept(directory.ChangePeriod(As(directory, "hr"), dan, Revision.Initial, Today.AddYears(-3), EmploymentType.Employee, Today.AddYears(-3), Today.AddMonths(-6)));
        directory = Accept(directory.CreatePerson(As(directory, "hr"), eve, Details("Eve", "Eng", "eve@example.com", Born), EmploymentType.Employee, Today.AddYears(-1)));
        return directory;
    }

    [Fact]
    public void Same_legal_names_ignoring_case_with_the_same_date_of_birth_is_a_likely_duplicate()
    {
        var directory = Setup(out var dan, out _);

        Assert.Equal([dan], directory.LikelyDuplicates(As(directory, "hr"), Details("DANIEL JAMES", "doyle", dateOfBirth: Born)).Select(p => p.Id));
        Assert.Empty(directory.LikelyDuplicates(As(directory, "hr"), Details("Daniel James", "Doyle", dateOfBirth: Born.AddDays(1))));
        Assert.Empty(directory.LikelyDuplicates(As(directory, "hr"), Details("Daniel James", "Doyle")));
    }

    [Fact]
    public void A_shared_work_or_personal_email_is_a_likely_duplicate()
    {
        var directory = Setup(out var dan, out var eve);

        Assert.Equal([dan], directory.LikelyDuplicates(As(directory, "hr"), Details("D", "D", personalEmail: "DAN@example.com")).Select(p => p.Id));
        Assert.Equal([dan], directory.LikelyDuplicates(As(directory, "hr"), Details("D", "D", workEmail: "dan@home.example")).Select(p => p.Id));
        Assert.Equal([eve], directory.LikelyDuplicates(As(directory, "hr"), Details("E", "E", workEmail: "eve@example.com")).Select(p => p.Id));
    }

    [Fact]
    public void Deleted_people_are_never_likely_duplicates_and_only_HR_is_warned()
    {
        var directory = Setup(out var dan, out _);
        Assert.Empty(directory.LikelyDuplicates(As(directory, "rita"), Details("Daniel James", "Doyle", dateOfBirth: Born)));

        directory = Accept(directory.Delete(As(directory, "hr"), dan, Revision.Initial.Next()));

        Assert.Empty(directory.LikelyDuplicates(As(directory, "hr"), Details("Daniel James", "Doyle", dateOfBirth: Born)));
    }

    [Fact]
    public void Approving_as_a_rehire_adds_a_period_to_the_departed_person_and_links_the_request()
    {
        var directory = Setup(out var dan, out _);
        var id = RequestId.New();
        directory = Accept(directory.SubmitRequest(As(directory, "rita"), id,
            new NewPerson(Details("Daniel", "Doyle", dateOfBirth: Born), EmploymentType.Contractor, Today.AddDays(7)), Now));

        directory = Accept(directory.ApproveAsRehire(As(directory, "hr"), id, dan, Revision.Initial.Next()));

        var person = directory.Profile(As(directory, "hr"), dan)!;
        Assert.Equal(2, person.Periods!.Count);
        Assert.Equal("Dan Doyle", person.DisplayName);
        Assert.Equal(EmploymentType.Contractor, person.Profile!.EmploymentType);
        Assert.Equal(Today.AddDays(7), person.Profile.Start);
        var request = directory.Requests(As(directory, "hr")).Single();
        Assert.Equal(RequestState.Approved, request.State);
        Assert.Equal(dan, request.Person);
    }

    [Fact]
    public void Only_a_person_whose_latest_period_has_ended_can_be_rehired_from_a_request()
    {
        var directory = Setup(out _, out var eve);
        var id = RequestId.New();
        directory = Accept(directory.SubmitRequest(As(directory, "rita"), id, new NewPerson(Details("Eve", "Eng"), EmploymentType.Employee, Today.AddDays(7)), Now));

        Assert.Equal(Rejection.NotEnded, Reject(directory.ApproveAsRehire(As(directory, "hr"), id, eve, Revision.Initial)));
        Assert.Equal(RequestState.Pending, directory.Requests(As(directory, "hr")).Single().State);
    }
}
