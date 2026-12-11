using MyShell.PeopleDomain;
using Xunit;
using static People.Domain.Tests.Support;

namespace People.Domain.Tests;

public class PersonTests
{
    [Fact]
    public void A_created_person_gets_the_next_employee_number_and_shows_a_derived_display_name()
    {
        var first = PersonId.New();
        var second = PersonId.New();
        var directory = PeopleDirectory.Empty;

        directory = Accept(directory.CreatePerson(AdminOf(directory), first, Details("Mary Anne", "Smith"), EmploymentType.Employee, Today));
        directory = Accept(directory.CreatePerson(AdminOf(directory), second, Details("Robert", "Jones", preferred: "Bob"), EmploymentType.Contractor, Today.AddDays(7)));

        var mary = directory.Profile(AdminOf(directory), first)!;
        Assert.Equal("E000001", mary.EmployeeNumber.Value);
        Assert.Equal("Mary Smith", mary.DisplayName);
        Assert.Equal(Revision.Initial, mary.Revision);
        Assert.Equal(Status.Active, mary.Profile!.Status);
        var bob = directory.Profile(AdminOf(directory), second)!;
        Assert.Equal("E000002", bob.EmployeeNumber.Value);
        Assert.Equal("Bob Jones", bob.DisplayName);
        Assert.Equal(Status.Pending, bob.Profile!.Status);
        Assert.Equal(EmploymentType.Contractor, bob.Profile.EmploymentType);
    }

    [Fact]
    public void Employee_numbers_follow_the_configured_prefix_and_padding()
    {
        var id = PersonId.New();
        var directory = PeopleDirectory.Empty.WithNumbering(new EmployeeNumbering("P-", 4));

        directory = Accept(directory.CreatePerson(AdminOf(directory), id, Details("Ann", "Lee"), EmploymentType.Employee, Today));

        Assert.Equal("P-0001", directory.Profile(AdminOf(directory), id)!.EmployeeNumber.Value);
    }

    [Fact]
    public void A_work_email_in_use_by_someone_neither_departed_nor_deleted_is_rejected_regardless_of_case()
    {
        var directory = PeopleDirectory.Empty.WithPerson(PersonId.New(), "Ann", "Lee", workEmail: "ann@example.com");

        Assert.Equal(Rejection.DuplicateWorkEmail,
            Reject(directory.CreatePerson(AdminOf(directory), PersonId.New(), Details("Anne", "Leigh", "ANN@example.com"), EmploymentType.Employee, Today)));
    }

    [Fact]
    public void A_work_email_held_only_by_a_departed_person_can_be_used_again()
    {
        var departed = PersonId.New();
        var directory = PeopleDirectory.Empty.WithPerson(departed, "Ann", "Lee", workEmail: "ann@example.com", start: Today.AddYears(-2));
        directory = Accept(directory.ChangePeriod(AdminOf(directory), departed, Revision.Initial, Today.AddYears(-2), EmploymentType.Employee, Today.AddYears(-2), Today.AddDays(-1)));

        Accept(directory.CreatePerson(AdminOf(directory), PersonId.New(), Details("Anne", "Leigh", "ann@example.com"), EmploymentType.Employee, Today));
    }

    [Fact]
    public void A_date_of_birth_in_the_future_is_rejected()
    {
        Assert.Equal(Rejection.FutureDateOfBirth,
            Reject(PeopleDirectory.Empty.CreatePerson(AdminOf(PeopleDirectory.Empty), PersonId.New(), Details("Ann", "Lee", dateOfBirth: Today.AddDays(1)), EmploymentType.Employee, Today)));
    }

    [Fact]
    public void Changing_a_person_needs_the_current_revision_and_increments_it()
    {
        var id = PersonId.New();
        var directory = PeopleDirectory.Empty.WithPerson(id, "Ann", "Lee");

        directory = Accept(directory.ChangePerson(AdminOf(directory), id, Revision.Initial, Details("Ann", "Lee-Smith", "ann@example.com")));

        var ann = directory.Profile(AdminOf(directory), id)!;
        Assert.Equal("Ann Lee-Smith", ann.DisplayName);
        Assert.Equal(2, ann.Revision!.Value.Value);
        Assert.Equal(Rejection.StaleRevision, Reject(directory.ChangePerson(AdminOf(directory), id, Revision.Initial, Details("Ann", "Lee"))));
        Assert.Equal(Rejection.UnknownPerson, Reject(directory.ChangePerson(AdminOf(directory), PersonId.New(), Revision.Initial, Details("Ann", "Lee"))));
    }

    [Fact]
    public void Changing_a_person_keeps_their_own_work_email_but_not_someone_elses()
    {
        var ann = PersonId.New();
        var directory = PeopleDirectory.Empty.WithPerson(ann, "Ann", "Lee", workEmail: "ann@example.com").WithPerson(PersonId.New(), "Bo", "Ng", workEmail: "bo@example.com");

        directory = Accept(directory.ChangePerson(AdminOf(directory), ann, Revision.Initial, Details("Ann", "Lee", "ann@example.com", preferred: "Annie")));

        Assert.Equal(Rejection.DuplicateWorkEmail, Reject(directory.ChangePerson(AdminOf(directory), ann, Revision.Initial.Next(), Details("Ann", "Lee", "bo@example.com"))));
    }
}

public class BootstrapTests
{
    [Fact]
    public void While_nobody_holds_HR_only_the_installing_administrator_can_create_people()
    {
        var directory = PeopleDirectory.Empty;

        Assert.True(AdminOf(directory).HasHrRights);
        Assert.Equal(Rejection.Forbidden, Reject(directory.CreatePerson(As(directory, "someone"), PersonId.New(), Details("Ann", "Lee"), EmploymentType.Employee, Today)));
        Assert.Equal(Rejection.Forbidden, Reject(directory.CreatePerson(directory.AccessFor(null, Admin, Today), PersonId.New(), Details("Ann", "Lee"), EmploymentType.Employee, Today)));
    }

    [Fact]
    public void Once_anyone_holds_HR_the_administrator_has_no_HR_rights_and_the_HR_holder_does()
    {
        var directory = WithHr(out var hr);

        Assert.False(AdminOf(directory).HasHrRights);
        Assert.Equal(Rejection.Forbidden, Reject(directory.CreatePerson(AdminOf(directory), PersonId.New(), Details("Ann", "Lee"), EmploymentType.Employee, Today)));
        var access = As(directory, "hr");
        Assert.Equal(hr, access.Self);
        Assert.True(access.IsHr);
        Accept(directory.CreatePerson(access, PersonId.New(), Details("Ann", "Lee"), EmploymentType.Employee, Today));
    }

    [Fact]
    public void HR_is_whoever_holds_the_designation_on_the_date_and_bootstrap_mode_returns_when_the_HR_unit_empties()
    {
        var directory = WithHr(out var hr).KnowDesignation(hr, Designation.Hr, Today.AddDays(10), false);

        Assert.True(As(directory, "hr").HasHrRights);
        Assert.False(As(directory, "hr", Today.AddDays(10)).HasHrRights);
        Assert.False(AdminOf(directory).HasHrRights);
        Assert.True(AdminOf(directory, Today.AddDays(10)).HasHrRights);
    }

    [Fact]
    public void A_non_HR_user_cannot_change_people()
    {
        var ann = PersonId.New();
        var directory = WithHr(out _).WithPerson(PersonId.New(), "Bo", "Ng", "bo").WithPerson(ann, "Ann", "Lee");

        Assert.Equal(Rejection.Forbidden, Reject(directory.ChangePerson(As(directory, "bo"), ann, Revision.Initial, Details("Ann", "Lee-Smith"))));
    }
}
