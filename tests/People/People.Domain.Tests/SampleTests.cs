using System.Security.Cryptography;
using System.Text;
using MyShell.PeopleDomain;
using Xunit;
using static People.Domain.Tests.Support;

namespace People.Domain.Tests;

/// <summary>AC-10: the developer sample.</summary>
public class SampleTests
{
    private static readonly string[] OrganisationSamplePeople =
    [
        "Olivia Hart", "Marcus Webb", "Priya Nair", "Tom Fischer", "Claire Dubois", "Julien Moreau", "Amelie Laurent", "Grace Okafor",
        "Daniel Kim", "Sofia Rossi", "Liam O'Brien", "Mei Chen", "Hannah Scott", "Ravi Patel", "Jack Wilson", "Zara Ahmed", "Noah Taylor",
        "Emma Clarke", "Lucas Brown", "Isla Murphy", "Ethan Wright", "Chloe Martin", "Oliver Green", "Ava Thompson", "Mia Robinson",
    ];

    /// <summary>The id Organisation's sample gives a person, derived here independently of People's code.</summary>
    private static PersonId OrganisationId(string name)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("myshell-organisation-sample:person:" + name)).AsSpan(0, 16).ToArray();
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x80);
        return new PersonId(new Guid(bytes));
    }

    private static PeopleDirectory Loaded() => Accept(PeopleDirectory.Empty.WithSamplePeople(Today));

    private static PersonView Find(PeopleDirectory directory, string name) =>
        directory.Search(As(directory, "grace.okafor"), name, null).Items.Single();

    [Fact]
    public void The_sample_contains_Organisations_25_people_with_the_same_ids_and_linked_logins()
    {
        var directory = Loaded();

        foreach (var name in OrganisationSamplePeople)
        {
            var view = directory.Profile(As(directory, "grace.okafor"), OrganisationId(name));
            Assert.NotNull(view);
            Assert.Equal(name, view.DisplayName);
            Assert.Equal(Status.Active, view.Profile!.Status);
            Assert.Equal(OrganisationId(name), As(directory, view.Login!.Value.Value).Self);
        }
    }

    [Fact]
    public void Once_People_is_fed_by_Organisation_the_sample_seeds_no_reporting_lines_or_designations()
    {
        var fed = PeopleDirectory.Empty.BootstrapOrganisation([], []);

        var directory = Accept(fed.WithSamplePeople(Today));

        // The people are created, but who manages them and who holds HR come only from Organisation.
        Assert.Equal(29, directory.Search(AdminOf(directory), null, null).Total);
        Assert.True(AdminOf(directory).IsBootstrapAdministrator);
        Assert.False(As(directory, "grace.okafor").HasHrRights);
        Assert.Equal(Visibility.Basic, directory.Profile(As(directory, "liam.obrien"), OrganisationId("Mei Chen"))!.Visibility);
    }

    [Fact]
    public void The_HR_unit_holds_HR_so_bootstrap_mode_has_ended()
    {
        var directory = Loaded();

        Assert.True(As(directory, "grace.okafor").IsHr);
        Assert.True(As(directory, "daniel.kim").IsHr);
        Assert.False(AdminOf(directory).HasHrRights);
        Assert.False(As(directory, "mei.chen").HasHrRights);
    }

    [Fact]
    public void Reporting_lines_include_a_job_share_an_escalation_past_a_vacancy_acting_cover_and_a_future_restructure()
    {
        var directory = Loaded();
        PersonId jack = OrganisationId("Jack Wilson"), emma = OrganisationId("Emma Clarke"), chloe = OrganisationId("Chloe Martin");

        Assert.Equal(Visibility.Manager, directory.Profile(As(directory, "hannah.scott"), jack)!.Visibility);
        Assert.Equal(Visibility.Manager, directory.Profile(As(directory, "ravi.patel"), jack)!.Visibility);
        Assert.Equal(Visibility.Manager, directory.Profile(As(directory, "tom.fischer"), emma)!.Visibility);
        Assert.Equal(Visibility.Basic, directory.Profile(As(directory, "noah.taylor"), emma)!.Visibility);
        Assert.Equal(Visibility.Manager, directory.Profile(As(directory, "noah.taylor", Today.AddDays(61)), emma)!.Visibility);
        Assert.Equal(Visibility.Manager, directory.Profile(As(directory, "julien.moreau"), OrganisationId("Mia Robinson"))!.Visibility);
        var nextMonth = new DateOnly(Today.Year, Today.Month, 1).AddMonths(1);
        Assert.Equal(Visibility.Manager, directory.Profile(As(directory, "ethan.wright", nextMonth.AddDays(-1)), chloe)!.Visibility);
        Assert.Equal(Visibility.Manager, directory.Profile(As(directory, "claire.dubois", nextMonth), chloe)!.Visibility);
    }

    [Fact]
    public void The_sample_covers_departed_rehired_contractor_to_employee_future_starter_and_deleted_people()
    {
        var directory = Loaded();

        Assert.Equal(Status.Departed, Find(directory, "Ben Carter").Profile!.Status);
        var rosa = Find(directory, "Rosa Diaz");
        Assert.Equal(2, rosa.Periods!.Count);
        Assert.Equal(Status.Active, rosa.Profile!.Status);
        var kai = Find(directory, "Kai Nguyen");
        Assert.Equal([EmploymentType.Contractor, EmploymentType.Employee], kai.Periods!.Select(p => p.Type));
        Assert.Equal(Status.Pending, Find(directory, "Leo Park").Profile!.Status);
        Assert.Empty(directory.Search(As(directory, "grace.okafor"), "error", null).Items);
        var deleted = directory.Resolve(SampleId("Pat Error"))!;
        Assert.True(deleted.Deleted);
    }

    private static PersonId SampleId(string name) => OrganisationId(name);

    [Fact]
    public void The_sample_has_pending_requests_and_one_matches_a_departed_person()
    {
        var directory = Loaded();
        var hr = As(directory, "grace.okafor");

        var pending = directory.Requests(hr).Where(r => r.State == RequestState.Pending).ToList();
        Assert.True(pending.Count >= 2);
        var ben = Find(directory, "Ben Carter").Id;
        Assert.Contains(pending, r => directory.LikelyDuplicates(hr, r.Submitted.Details).Any(p => p.Id == ben));
        Assert.Contains(pending, r => directory.LikelyDuplicates(hr, r.Submitted.Details).Count == 0);
    }

    [Fact]
    public void Loading_again_even_on_a_later_day_or_after_edits_adds_and_changes_nothing()
    {
        var directory = Loaded();
        var mei = Find(directory, "Mei Chen");
        directory = Accept(directory.ChangePerson(As(directory, "grace.okafor"), mei.Id, mei.Revision!.Value, mei.Details! with { PreferredName = Name.Parse("May") }));

        var again = Accept(directory.WithSamplePeople(Today.AddDays(40)));

        Assert.Empty(again.FactsSince(directory, Today));
        Assert.Equal(directory.Requests(As(directory, "grace.okafor")).Count, again.Requests(As(again, "grace.okafor")).Count);
        Assert.Equal("May Chen", again.Profile(As(again, "grace.okafor"), mei.Id)!.DisplayName);
    }
}
