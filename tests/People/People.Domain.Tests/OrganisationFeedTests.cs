using MyShell.PeopleDomain;
using Xunit;
using static People.Domain.Tests.Support;

namespace People.Domain.Tests;

/// <summary>
/// People slice 2, S2-1 and S2-2: the Organisation replica fed by Organisation's snapshot and its
/// <c>reportingLine.changed</c> and <c>designation.changed</c> facts.
/// </summary>
public class OrganisationFeedTests
{
    private static readonly DateOnly Next = Today.AddDays(10);

    /// <summary>Ann reports to nobody yet; Max, linked to "max", may become her manager.</summary>
    private static PeopleDirectory Team(out PersonId ann, out PersonId max)
    {
        ann = PersonId.New();
        max = PersonId.New();
        return WithHr(out _).WithPerson(ann, "Ann", "Lee", "ann").WithPerson(max, "Max", "Roy", "max");
    }

    private static string Stored(PeopleDirectory directory) => System.Text.Json.JsonSerializer.Serialize(directory.ToDocument());

    private static Visibility? SeenBy(PeopleDirectory directory, string subject, PersonId id, DateOnly? on = null) =>
        directory.Profile(As(directory, subject, on), id)?.Visibility;

    [Fact]
    public void Bootstrapping_replaces_the_replica_with_Organisations_timelines()
    {
        var directory = Team(out var ann, out var max);
        Assert.True(As(directory, "hr").HasHrRights);

        var fed = directory.BootstrapOrganisation(
            [new ReportingLineEntry(ann, Next, [max])],
            [new DesignationEntry(max, Designation.Hr, Today.AddYears(-1), true)]);

        // Harriet's HR came from the earlier replica, which the snapshot replaces.
        Assert.False(As(fed, "hr").HasHrRights);
        Assert.True(As(fed, "max").HasHrRights);
        Assert.True(fed.FedByOrganisation);
        Assert.False(directory.FedByOrganisation);
    }

    [Fact]
    public void A_reporting_line_applies_from_its_effective_date_and_a_later_one_replaces_it()
    {
        var directory = Team(out var ann, out var max).BootstrapOrganisation([], [new DesignationEntry(PersonId.New(), Designation.Hr, Today.AddYears(-1), true)]);
        Assert.Equal(Visibility.Basic, SeenBy(directory, "max", ann));

        var managed = directory.KnowReportingLine(ann, Next, [max]);
        Assert.Equal(Visibility.Basic, SeenBy(managed, "max", ann, Next.AddDays(-1)));
        Assert.Equal(Visibility.Manager, SeenBy(managed, "max", ann, Next));

        var moved = managed.KnowReportingLine(ann, Next.AddDays(5), []);
        Assert.Equal(Visibility.Manager, SeenBy(moved, "max", ann, Next.AddDays(4)));
        Assert.Equal(Visibility.Basic, SeenBy(moved, "max", ann, Next.AddDays(5)));
    }

    [Fact]
    public void A_repeated_fact_changes_nothing_and_Organisations_facts_publish_nothing_from_People()
    {
        var directory = Team(out var ann, out var max).BootstrapOrganisation([], []);
        var once = directory.KnowReportingLine(ann, Next, [max]).KnowDesignation(max, Designation.Hr, Next, true);
        var twice = once.KnowReportingLine(ann, Next, [max]).KnowDesignation(max, Designation.Hr, Next, true);

        Assert.Equal(Stored(once), Stored(twice));
        Assert.Empty(once.FactsSince(directory, Today));
    }

    [Fact]
    public void Gaining_HR_in_Organisation_ends_bootstrap_mode_and_losing_it_brings_it_back()
    {
        var directory = Team(out _, out var max).BootstrapOrganisation([], []);
        Assert.True(AdminOf(directory).IsBootstrapAdministrator);

        var hr = directory.KnowDesignation(max, Designation.Hr, Next, true);
        Assert.True(AdminOf(hr, Next.AddDays(-1)).IsBootstrapAdministrator);
        Assert.False(AdminOf(hr, Next).IsBootstrapAdministrator);
        Assert.True(As(hr, "max", Next).HasHrRights);

        var left = hr.KnowDesignation(max, Designation.Hr, Next.AddDays(30), false);
        Assert.False(As(left, "max", Next.AddDays(30)).HasHrRights);
        Assert.True(AdminOf(left, Next.AddDays(30)).IsBootstrapAdministrator);
    }

    [Fact]
    public void Being_fed_by_Organisation_survives_storage()
    {
        var fed = Team(out _, out _).BootstrapOrganisation([], []);

        Assert.True(PeopleDirectory.FromDocument(fed.ToDocument()).FedByOrganisation);
    }
}
