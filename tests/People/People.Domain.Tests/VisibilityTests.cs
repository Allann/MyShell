using MyShell.PeopleDomain;
using Xunit;
using static People.Domain.Tests.Support;

namespace People.Domain.Tests;

/// <summary>The visibility table (AC-4a), viewer by viewer.</summary>
public class VisibilityTests
{
    private static readonly PersonId Ann = PersonId.New();
    private static readonly PersonId Manager = PersonId.New();
    private static readonly PersonId Acting = PersonId.New();
    private static readonly PersonId Other = PersonId.New();

    /// <summary>
    /// Ann reports to Max from a year ago; Ada acts as a second manager for the next 30 days; Oz is unrelated; Harriet holds HR.
    /// Ann's record has every protected field filled.
    /// </summary>
    private static PeopleDirectory Organisation()
    {
        var directory = WithHr(out var hr)
            .WithPerson(Manager, "Max", "Moss", "max")
            .WithPerson(Acting, "Ada", "Acton", "ada")
            .WithPerson(Other, "Oz", "Orr", "oz")
            .WithPerson(Ann, "Ann", "Lee", "ann");
        var full = Details("Ann", "Lee", "ann@work.example", new DateOnly(1990, 5, 1), personalEmail: "ann@home.example") with
        {
            PersonalPhone = Phone.Parse("0400 000 000"),
            HomeAddress = ["1 Home Street", "Brisbane QLD 4000"],
            EmergencyContacts = [new EmergencyContact(Name.Parse("Sam Lee")!.Value, Name.Parse("Partner"), Phone.Parse("0411 111 111")!.Value)],
        };
        directory = Accept(directory.ChangePerson(As(directory, "hr"), Ann, Revision.Initial.Next(), full));
        return directory
            .KnowDesignation(hr, Designation.Hr, Today.AddYears(-1), true)
            .KnowReportingLine(Ann, Today.AddYears(-1), [Manager])
            .KnowReportingLine(Ann, Today, [Manager, Acting])
            .KnowReportingLine(Ann, Today.AddDays(30), [Manager]);
    }

    [Theory]
    [InlineData("ann", Visibility.Full)]
    [InlineData("hr", Visibility.Full)]
    [InlineData("max", Visibility.Manager)]
    [InlineData("ada", Visibility.Manager)]
    [InlineData("oz", Visibility.Basic)]
    [InlineData("stranger", Visibility.Basic)]
    public void Each_viewer_sees_what_the_visibility_table_allows(string viewer, Visibility expected)
    {
        var directory = Organisation();

        Assert.Equal(expected, directory.Profile(As(directory, viewer), Ann)!.Visibility);
    }

    [Fact]
    public void The_person_and_HR_see_every_field_including_protected_ones()
    {
        var directory = Organisation();

        foreach (var viewer in new[] { "ann", "hr" })
        {
            var view = directory.Profile(As(directory, viewer), Ann)!;
            Assert.Equal(new DateOnly(1990, 5, 1), view.Details!.DateOfBirth);
            Assert.Equal("ann@home.example", view.Details.PersonalEmail!.Value.Value);
            Assert.Equal("0400 000 000", view.Details.PersonalPhone!.Value.Value);
            Assert.Equal(2, view.Details.HomeAddress.Count);
            Assert.Single(view.EmergencyContacts!);
            Assert.NotNull(view.Periods);
        }
    }

    [Fact]
    public void A_manager_sees_the_published_profile_and_emergency_contacts_but_no_protected_field()
    {
        var directory = Organisation();

        var view = directory.Profile(As(directory, "max"), Ann)!;

        Assert.Equal("ann@work.example", view.Profile!.WorkEmail!.Value.Value);
        Assert.Equal("E000005", view.Profile.EmployeeNumber.Value);
        Assert.Equal(Status.Active, view.Profile.Status);
        Assert.Equal("Sam Lee", Assert.Single(view.EmergencyContacts!).Name.Value);
        Assert.Null(view.Details);
        Assert.Null(view.Periods);
        Assert.Null(view.Login);
        Assert.Null(view.Revision);
    }

    [Fact]
    public void Everyone_else_sees_only_name_and_employee_number()
    {
        var directory = Organisation();

        var view = directory.Profile(As(directory, "oz"), Ann)!;

        Assert.Equal(new PersonView(Ann, Visibility.Basic, "Ann Lee", EmployeeNumber.Parse("E000005")!.Value), view);
    }

    [Fact]
    public void An_acting_manager_counts_only_for_their_dates()
    {
        var directory = Organisation();

        Assert.Equal(Visibility.Basic, directory.Profile(As(directory, "ada", Today.AddDays(-1)), Ann)!.Visibility);
        Assert.Equal(Visibility.Manager, directory.Profile(As(directory, "ada", Today.AddDays(29)), Ann)!.Visibility);
        Assert.Equal(Visibility.Basic, directory.Profile(As(directory, "ada", Today.AddDays(30)), Ann)!.Visibility);
        Assert.Equal(Visibility.Manager, directory.Profile(As(directory, "max", Today.AddDays(30)), Ann)!.Visibility);
    }

    [Fact]
    public void Losing_the_HR_designation_removes_HR_access()
    {
        var directory = Organisation();
        var hr = As(directory, "hr").Self!.Value;

        directory = directory.KnowDesignation(hr, Designation.Hr, Today.AddDays(5), false).KnowDesignation(Other, Designation.Hr, Today.AddDays(5), true);

        Assert.Equal(Visibility.Full, directory.Profile(As(directory, "hr", Today.AddDays(4)), Ann)!.Visibility);
        Assert.Equal(Visibility.Basic, directory.Profile(As(directory, "hr", Today.AddDays(5)), Ann)!.Visibility);
        Assert.Equal(Visibility.Full, directory.Profile(As(directory, "oz", Today.AddDays(5)), Ann)!.Visibility);
    }
}

public class SearchTests
{
    private static PeopleDirectory Staff(out PersonId hrPerson)
    {
        var directory = WithHr(out hrPerson);
        foreach (var (given, family) in new[] { ("Zoe", "Adams"), ("Mary Anne", "Brown"), ("Liam", "Chen"), ("Ava", "Diaz") })
            directory = directory.WithPerson(PersonId.New(), given, family, given.Split(' ')[0].ToLowerInvariant());
        return directory;
    }

    [Fact]
    public void Results_are_ordered_by_display_name_and_paged()
    {
        var directory = Staff(out _);

        var first = directory.Search(As(directory, "zoe"), null, null, page: 1, size: 2);
        var second = directory.Search(As(directory, "zoe"), null, null, page: 2, size: 2);
        var third = directory.Search(As(directory, "zoe"), null, null, page: 3, size: 2);

        Assert.Equal(5, first.Total);
        Assert.Equal(["Ava Diaz", "Harriet Reyes"], first.Items.Select(p => p.DisplayName));
        Assert.Equal(["Liam Chen", "Mary Brown"], second.Items.Select(p => p.DisplayName));
        Assert.Equal(["Zoe Adams"], third.Items.Select(p => p.DisplayName));
    }

    [Theory]
    [InlineData("mary", "Mary Brown")]
    [InlineData("ANNE", "Mary Brown")]
    [InlineData("brown", "Mary Brown")]
    [InlineData("e000003", "Mary Brown")]
    public void Text_matches_display_name_legal_names_and_employee_number_ignoring_case(string text, string expected)
    {
        var directory = Staff(out _);

        Assert.Equal(expected, Assert.Single(directory.Search(As(directory, "zoe"), text, null).Items).DisplayName);
    }

    [Fact]
    public void Each_result_shows_only_what_the_viewer_may_see()
    {
        var directory = Staff(out _);

        var results = directory.Search(As(directory, "zoe"), null, null).Items;

        Assert.Equal(Visibility.Full, results.Single(p => p.DisplayName == "Zoe Adams").Visibility);
        Assert.All(results.Where(p => p.DisplayName != "Zoe Adams"), p => Assert.Equal(Visibility.Basic, p.Visibility));
        Assert.All(directory.Search(As(directory, "hr"), null, null).Items, p => Assert.Equal(Visibility.Full, p.Visibility));
    }

    [Fact]
    public void The_status_filter_only_matches_people_whose_status_the_viewer_may_see()
    {
        var directory = Staff(out _);
        var liam = directory.Search(As(directory, "hr"), "liam", null).Items.Single();
        directory = Accept(directory.ChangePeriod(As(directory, "hr"), liam.Id, liam.Revision!.Value, liam.Profile!.Start, EmploymentType.Employee, liam.Profile.Start, Today.AddDays(-1)));

        Assert.Equal(["Liam Chen"], directory.Search(As(directory, "hr"), null, Status.Departed).Items.Select(p => p.DisplayName));
        Assert.Empty(directory.Search(As(directory, "zoe"), null, Status.Departed).Items);
        Assert.Equal(["Zoe Adams"], directory.Search(As(directory, "zoe"), null, Status.Active).Items.Select(p => p.DisplayName));
        // Departed people are still listed for everyone, by name and employee number.
        Assert.Contains("Liam Chen", directory.Search(As(directory, "zoe"), null, null).Items.Select(p => p.DisplayName));
    }

    [Fact]
    public void Deleted_people_are_not_found_by_anyone()
    {
        var directory = Staff(out _);
        var ava = directory.Search(As(directory, "hr"), "ava", null).Items.Single();

        directory = Accept(directory.Delete(As(directory, "hr"), ava.Id, ava.Revision!.Value));

        Assert.Empty(directory.Search(As(directory, "hr"), "ava", null).Items);
        Assert.Equal(4, directory.Search(As(directory, "zoe"), null, null).Total);
    }

    [Fact]
    public void WhoAmI_returns_the_linked_person_in_full_or_nothing()
    {
        var directory = Staff(out _);

        Assert.Equal("Liam Chen", directory.WhoAmI(As(directory, "liam"))!.DisplayName);
        Assert.Equal(Visibility.Full, directory.WhoAmI(As(directory, "liam"))!.Visibility);
        Assert.Null(directory.WhoAmI(As(directory, "unlinked")));
        Assert.Null(directory.WhoAmI(directory.AccessFor(null, null, Today)));
    }
}
