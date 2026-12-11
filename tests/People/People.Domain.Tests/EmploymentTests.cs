using MyShell.PeopleDomain;
using Xunit;
using static People.Domain.Tests.Support;

namespace People.Domain.Tests;

public class EmploymentTests
{
    private static readonly DateOnly Started = Today.AddYears(-2);

    private static PeopleDirectory Ended(PersonId id, DateOnly lastDay, out PeopleDirectory directory)
    {
        directory = PeopleDirectory.Empty.WithPerson(id, "Ann", "Lee", start: Started);
        return Accept(directory.ChangePeriod(AdminOf(directory), id, Revision.Initial, Started, EmploymentType.Employee, Started, lastDay));
    }

    [Fact]
    public void Recording_an_end_date_makes_the_person_departed_from_the_day_after()
    {
        var id = PersonId.New();
        var directory = Ended(id, Today, out _);

        Assert.Equal(Status.Active, directory.Profile(AdminOf(directory), id)!.Profile!.Status);
        Assert.Equal(Status.Departed, directory.Profile(AdminOf(directory, Today.AddDays(1)), id)!.Profile!.Status);
        Assert.Equal(Today, directory.Profile(AdminOf(directory), id)!.Profile!.End);
    }

    [Fact]
    public void Removing_the_end_date_undoes_the_departure()
    {
        var id = PersonId.New();
        var directory = Ended(id, Today.AddDays(-10), out _);

        directory = Accept(directory.ChangePeriod(AdminOf(directory), id, Revision.Initial.Next(), Started, EmploymentType.Employee, Started, null));

        Assert.Equal(Status.Active, directory.Profile(AdminOf(directory), id)!.Profile!.Status);
    }

    [Fact]
    public void An_end_before_the_start_or_an_unknown_period_is_rejected()
    {
        var id = PersonId.New();
        var directory = PeopleDirectory.Empty.WithPerson(id, "Ann", "Lee", start: Started);

        Assert.Equal(Rejection.InvalidPeriod, Reject(directory.ChangePeriod(AdminOf(directory), id, Revision.Initial, Started, EmploymentType.Employee, Started, Started.AddDays(-1))));
        Assert.Equal(Rejection.UnknownPeriod, Reject(directory.ChangePeriod(AdminOf(directory), id, Revision.Initial, Today, EmploymentType.Employee, Today, null)));
    }

    [Fact]
    public void A_rehire_adds_a_period_to_the_same_person_keeping_id_and_employee_number()
    {
        var id = PersonId.New();
        var directory = Ended(id, Today.AddMonths(-6), out var original);
        var number = original.Profile(AdminOf(original), id)!.EmployeeNumber;

        directory = Accept(directory.Rehire(AdminOf(directory), id, Revision.Initial.Next(), EmploymentType.Contractor, Today.AddDays(14)));

        var ann = directory.Profile(AdminOf(directory), id)!;
        Assert.Equal(number, ann.EmployeeNumber);
        Assert.Equal(2, ann.Periods!.Count);
        Assert.Equal(Status.Pending, ann.Profile!.Status);
        Assert.Equal(EmploymentType.Contractor, ann.Profile.EmploymentType);
        Assert.Equal(Today.AddDays(14), ann.Profile.Start);
        Assert.Null(ann.Profile.End);
        Assert.Equal(Status.Active, directory.Profile(AdminOf(directory, Today.AddDays(14)), id)!.Profile!.Status);
    }

    [Fact]
    public void A_rehire_needs_the_latest_period_ended_and_must_start_after_it()
    {
        var id = PersonId.New();
        var open = PeopleDirectory.Empty.WithPerson(id, "Ann", "Lee", start: Started);
        Assert.Equal(Rejection.NotEnded, Reject(open.Rehire(AdminOf(open), id, Revision.Initial, EmploymentType.Employee, Today)));

        var ended = Ended(id, Today.AddDays(-1), out _);
        Assert.Equal(Rejection.OverlappingPeriods, Reject(ended.Rehire(AdminOf(ended), id, Revision.Initial.Next(), EmploymentType.Employee, Today.AddDays(-1))));
        Accept(ended.Rehire(AdminOf(ended), id, Revision.Initial.Next(), EmploymentType.Employee, Today));
    }

    [Fact]
    public void A_change_of_type_ends_one_period_and_starts_the_next()
    {
        var id = PersonId.New();
        var directory = PeopleDirectory.Empty.WithPerson(id, "Ann", "Lee", start: Started);
        directory = Accept(directory.ChangePeriod(AdminOf(directory), id, Revision.Initial, Started, EmploymentType.Contractor, Started, Today.AddDays(-1)));

        directory = Accept(directory.Rehire(AdminOf(directory), id, Revision.Initial.Next(), EmploymentType.Employee, Today));

        var ann = directory.Profile(AdminOf(directory), id)!;
        Assert.Equal([EmploymentType.Contractor, EmploymentType.Employee], ann.Periods!.Select(p => p.Type));
        Assert.Equal(Status.Active, ann.Profile!.Status);
    }

    [Fact]
    public void Correcting_an_earlier_period_cannot_make_it_overlap_a_later_one()
    {
        var id = PersonId.New();
        var directory = Ended(id, Today.AddMonths(-6), out _);
        directory = Accept(directory.Rehire(AdminOf(directory), id, Revision.Initial.Next(), EmploymentType.Employee, Today.AddMonths(-3)));

        Assert.Equal(Rejection.OverlappingPeriods, Reject(directory.ChangePeriod(AdminOf(directory), id, Revision.Initial.Next().Next(), Started, EmploymentType.Employee, Started, Today.AddMonths(-2))));
        Assert.Equal(Rejection.OverlappingPeriods, Reject(directory.ChangePeriod(AdminOf(directory), id, Revision.Initial.Next().Next(), Started, EmploymentType.Employee, Started, null)));
    }

    [Fact]
    public void A_rehire_cannot_take_a_work_email_an_active_person_now_holds()
    {
        var ann = PersonId.New();
        var directory = PeopleDirectory.Empty.WithPerson(ann, "Ann", "Lee", start: Started, workEmail: "ann@example.com");
        directory = Accept(directory.ChangePeriod(AdminOf(directory), ann, Revision.Initial, Started, EmploymentType.Employee, Started, Today.AddDays(-30)));
        directory = directory.WithPerson(PersonId.New(), "Anne", "Leigh", workEmail: "ann@example.com");

        Assert.Equal(Rejection.DuplicateWorkEmail, Reject(directory.Rehire(AdminOf(directory), ann, Revision.Initial.Next(), EmploymentType.Employee, Today)));
    }
}

public class EmployeeNumberAndLoginTests
{
    [Fact]
    public void HR_can_change_an_employee_number_to_one_nobody_else_has_ever_held()
    {
        var ann = PersonId.New();
        var bo = PersonId.New();
        var directory = PeopleDirectory.Empty.WithPerson(ann, "Ann", "Lee").WithPerson(bo, "Bo", "Ng");

        Assert.Equal(Rejection.DuplicateEmployeeNumber, Reject(directory.ChangeEmployeeNumber(AdminOf(directory), ann, Revision.Initial, EmployeeNumber.Parse("e000002")!.Value)));
        directory = Accept(directory.ChangeEmployeeNumber(AdminOf(directory), ann, Revision.Initial, EmployeeNumber.Parse("A-17")!.Value));
        Assert.Equal("A-17", directory.Profile(AdminOf(directory), ann)!.EmployeeNumber.Value);

        // Ann's old number is never reused, by HR or by assignment.
        Assert.Equal(Rejection.DuplicateEmployeeNumber, Reject(directory.ChangeEmployeeNumber(AdminOf(directory), bo, Revision.Initial, EmployeeNumber.Parse("E000001")!.Value)));
        var cy = PersonId.New();
        directory = directory.WithPerson(cy, "Cy", "Oh");
        Assert.Equal("E000003", directory.Profile(AdminOf(directory), cy)!.EmployeeNumber.Value);
    }

    [Fact]
    public void An_assigned_number_skips_one_HR_has_already_given_someone()
    {
        var ann = PersonId.New();
        var directory = PeopleDirectory.Empty.WithPerson(ann, "Ann", "Lee");
        directory = Accept(directory.ChangeEmployeeNumber(AdminOf(directory), ann, Revision.Initial, EmployeeNumber.Parse("E000002")!.Value));

        var bo = PersonId.New();
        directory = directory.WithPerson(bo, "Bo", "Ng");

        Assert.Equal("E000003", directory.Profile(AdminOf(directory), bo)!.EmployeeNumber.Value);
    }

    [Fact]
    public void One_login_links_to_at_most_one_person_and_the_link_identifies_the_viewer()
    {
        var ann = PersonId.New();
        var bo = PersonId.New();
        var directory = PeopleDirectory.Empty.WithPerson(ann, "Ann", "Lee", "ann").WithPerson(bo, "Bo", "Ng");

        Assert.Equal(Rejection.DuplicateLoginSubject, Reject(directory.LinkLogin(AdminOf(directory), bo, Revision.Initial, Subject("ann"))));
        Assert.Equal(ann, As(directory, "ann").Self);
        Assert.Null(As(directory, "nobody").Self);

        directory = Accept(directory.LinkLogin(AdminOf(directory), ann, Revision.Initial.Next(), null));
        Assert.Null(As(directory, "ann").Self);
        Accept(directory.LinkLogin(AdminOf(directory), bo, Revision.Initial, Subject("ann")));
    }
}

public class DeletionTests
{
    [Fact]
    public void A_deleted_person_is_hidden_from_everyone_but_HR_and_still_resolves_to_their_name()
    {
        var ann = PersonId.New();
        var directory = PeopleDirectory.Empty.WithPerson(ann, "Ann", "Lee").WithPerson(PersonId.New(), "Bo", "Ng", "bo");

        directory = Accept(directory.Delete(AdminOf(directory), ann, Revision.Initial));

        Assert.Null(directory.Profile(As(directory, "bo"), ann));
        Assert.True(directory.Profile(AdminOf(directory), ann)!.Profile!.Deleted);
        Assert.Equal(new PersonReference(ann, "Ann Lee", EmployeeNumber.Parse("E000001")!.Value, true), directory.Resolve(ann));
        Assert.Null(directory.Resolve(PersonId.New()));
    }

    [Fact]
    public void A_deleted_person_cannot_be_changed_or_deleted_again_and_frees_their_login_and_work_email()
    {
        var ann = PersonId.New();
        var directory = PeopleDirectory.Empty.WithPerson(ann, "Ann", "Lee", "ann", workEmail: "ann@example.com");

        directory = Accept(directory.Delete(AdminOf(directory), ann, Revision.Initial.Next()));

        Assert.Equal(Rejection.Deleted, Reject(directory.Delete(AdminOf(directory), ann, Revision.Initial.Next().Next())));
        Assert.Equal(Rejection.Deleted, Reject(directory.ChangePerson(AdminOf(directory), ann, Revision.Initial.Next().Next(), Details("Ann", "Lee"))));
        Assert.Null(As(directory, "ann").Self);
        directory.WithPerson(PersonId.New(), "Anne", "Leigh", "ann", workEmail: "ann@example.com");
    }

    [Fact]
    public void Only_HR_can_delete()
    {
        var ann = PersonId.New();
        var directory = WithHr(out _).WithPerson(ann, "Ann", "Lee", "ann");

        Assert.Equal(Rejection.Forbidden, Reject(directory.Delete(As(directory, "ann"), ann, Revision.Initial.Next())));
    }
}
