using MyShell.PeopleDomain;
using Xunit;
using static People.Domain.Tests.Support;

namespace People.Domain.Tests;

/// <summary>Published facts (AC-5), found by comparing the directory before and after each change.</summary>
public class FactTests
{
    private static readonly DateOnly Started = Today.AddYears(-1);

    private static PersonFact Single(PeopleDirectory before, Result<PeopleDirectory> change, out PeopleDirectory after)
    {
        after = Accept(change);
        return Assert.Single(after.FactsSince(before, Today));
    }

    [Fact]
    public void Creating_a_person_publishes_person_registered_with_the_published_profile()
    {
        var id = PersonId.New();
        var before = PeopleDirectory.Empty;

        var fact = Single(before, before.CreatePerson(AdminOf(before), id, Details("Ann", "Lee", "ann@example.com", preferred: "Annie"), EmploymentType.Employee, Started), out _);

        Assert.Equal("person.registered", fact.Type);
        Assert.Equal(new PublishedProfile(id, 1, "Annie Lee", Name.Parse("Annie"), Email.Parse("ann@example.com"), null,
            EmployeeNumber.Parse("E000001")!.Value, EmploymentType.Employee, Status.Active, Started, null, false), fact.Profile);
        Assert.Null(fact.LastDay);
    }

    [Fact]
    public void Changing_a_published_field_publishes_person_profileChanged_with_a_higher_version()
    {
        var id = PersonId.New();
        var before = PeopleDirectory.Empty.WithPerson(id, "Ann", "Lee", start: Started);

        var fact = Single(before, before.ChangePerson(AdminOf(before), id, Revision.Initial, Details("Ann", "Lee", "ann@example.com")), out var after);
        Assert.Equal("person.profileChanged", fact.Type);
        Assert.Equal(2, fact.Profile.Version);
        Assert.Equal("ann@example.com", fact.Profile.WorkEmail!.Value.Value);

        var renumbered = Single(after, after.ChangeEmployeeNumber(AdminOf(after), id, Revision.Initial.Next(), EmployeeNumber.Parse("A-1")!.Value), out _);
        Assert.Equal("person.profileChanged", renumbered.Type);
        Assert.Equal(3, renumbered.Profile.Version);
    }

    [Fact]
    public void Changes_only_to_unpublished_fields_publish_nothing()
    {
        var id = PersonId.New();
        var before = PeopleDirectory.Empty.WithPerson(id, "Ann", "Lee", start: Started);
        var protectedOnly = Details("Ann", "Lee", dateOfBirth: new DateOnly(1990, 1, 1), personalEmail: "ann@home.example") with
        {
            HomeAddress = ["1 Home Street"],
            EmergencyContacts = [new EmergencyContact(Name.Parse("Sam")!.Value, null, Phone.Parse("1")!.Value)],
        };

        var after = Accept(before.ChangePerson(AdminOf(before), id, Revision.Initial, protectedOnly));
        Assert.Empty(after.FactsSince(before, Today));
        var linked = Accept(after.LinkLogin(AdminOf(after), id, Revision.Initial.Next(), Subject("ann")));
        Assert.Empty(linked.FactsSince(after, Today));
    }

    [Fact]
    public void Recording_an_end_date_publishes_person_departed_with_the_last_day_and_removing_it_publishes_employmentChanged()
    {
        var id = PersonId.New();
        var before = PeopleDirectory.Empty.WithPerson(id, "Ann", "Lee", start: Started);

        var departed = Single(before, before.ChangePeriod(AdminOf(before), id, Revision.Initial, Started, EmploymentType.Employee, Started, Today.AddDays(20)), out var ended);
        Assert.Equal("person.departed", departed.Type);
        Assert.Equal(Today.AddDays(20), departed.LastDay);
        Assert.Equal(Today.AddDays(20), departed.Profile.End);
        Assert.Equal(Status.Active, departed.Profile.Status);

        var moved = Single(ended, ended.ChangePeriod(AdminOf(ended), id, Revision.Initial.Next(), Started, EmploymentType.Employee, Started, Today.AddDays(10)), out var moved10);
        Assert.Equal("person.departed", moved.Type);
        Assert.Equal(Today.AddDays(10), moved.LastDay);

        var undone = Single(moved10, moved10.ChangePeriod(AdminOf(moved10), id, Revision.Initial.Next().Next(), Started, EmploymentType.Employee, Started, null), out _);
        Assert.Equal("person.employmentChanged", undone.Type);
        Assert.Null(undone.Profile.End);
    }

    [Fact]
    public void Rehiring_or_correcting_a_period_publishes_person_employmentChanged()
    {
        var id = PersonId.New();
        var before = PeopleDirectory.Empty.WithPerson(id, "Ann", "Lee", start: Started);

        var corrected = Single(before, before.ChangePeriod(AdminOf(before), id, Revision.Initial, Started, EmploymentType.Contractor, Started, null), out var contractor);
        Assert.Equal("person.employmentChanged", corrected.Type);
        Assert.Equal(EmploymentType.Contractor, corrected.Profile.EmploymentType);

        var ended = Accept(contractor.ChangePeriod(AdminOf(contractor), id, Revision.Initial.Next(), Started, EmploymentType.Contractor, Started, Today.AddDays(-1)));
        var rehired = Single(ended, ended.Rehire(AdminOf(ended), id, Revision.Initial.Next().Next(), EmploymentType.Employee, Today), out _);
        Assert.Equal("person.employmentChanged", rehired.Type);
        Assert.Equal((EmploymentType.Employee, Today, (DateOnly?)null), (rehired.Profile.EmploymentType, rehired.Profile.Start, rehired.Profile.End));
    }

    [Fact]
    public void Deleting_publishes_a_person_deleted_tombstone_carrying_the_name()
    {
        var id = PersonId.New();
        var before = PeopleDirectory.Empty.WithPerson(id, "Ann", "Lee", start: Started);

        var fact = Single(before, before.Delete(AdminOf(before), id, Revision.Initial), out _);

        Assert.Equal("person.deleted", fact.Type);
        Assert.True(fact.Profile.Deleted);
        Assert.Equal("Ann Lee", fact.Profile.DisplayName);
        Assert.Equal(2, fact.Profile.Version);
    }

    [Fact]
    public void Requests_publish_nothing_until_approval_registers_the_person()
    {
        var before = PeopleDirectory.Empty.WithPerson(PersonId.New(), "Rita", "Ray", "rita");
        var request = RequestId.New();
        var submitted = Accept(before.SubmitRequest(As(before, "rita"), request, new NewPerson(Details("Nina", "Novak"), EmploymentType.Employee, Today), DateTimeOffset.UnixEpoch));
        Assert.Empty(submitted.FactsSince(before, Today));

        var fact = Single(submitted, submitted.ApproveAsNewPerson(AdminOf(submitted), request, PersonId.New()), out _);
        Assert.Equal("person.registered", fact.Type);
        Assert.Equal("Nina Novak", fact.Profile.DisplayName);
    }

    [Fact]
    public void Replica_updates_publish_nothing()
    {
        var id = PersonId.New();
        var before = PeopleDirectory.Empty.WithPerson(id, "Ann", "Lee");

        Assert.Empty(before.KnowDesignation(id, Designation.Hr, Today, true).KnowReportingLine(id, Today, [PersonId.New()]).FactsSince(before, Today));
    }
}
