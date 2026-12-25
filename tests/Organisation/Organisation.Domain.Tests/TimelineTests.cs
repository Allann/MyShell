using MyShell.OrganisationDomain;
using Xunit;
using static Organisation.Domain.Tests.UnitTests;

namespace Organisation.Domain.Tests;

/// <summary>
/// People slice 2, S2-2: the snapshot's derived timelines. A consumer holding only the timelines answers "who manages
/// this person" and "do they hold this designation" exactly as Organisation does, on every date.
/// </summary>
public class TimelineTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);
    private static readonly Designation Hr = Designation.Parse("HR")!.Value;

    /// <summary>What a consumer holding the timeline knows on a date: the latest entry on or before it, or nothing.</summary>
    private static (PositionId?, string) LineOn(Timelines timelines, PersonId person, DateOnly date) =>
        timelines.ReportingLines.Where(f => f.Person == person && f.Effective <= date).MaxBy(f => f.Effective) is { } line
            ? (line.ManagingPosition, Managers(line.Managers))
            : (null, "");

    private static bool HoldsOn(Timelines timelines, PersonId person, Designation designation, DateOnly date) =>
        timelines.Designations.Where(f => f.Person == person && f.Designation == designation && f.Effective <= date).MaxBy(f => f.Effective)?.Held ?? false;

    private static string Managers(IEnumerable<PersonId> managers) => string.Join(",", managers.Select(m => m.Value).Order());

    private static IEnumerable<DateOnly> Days(DateOnly from, DateOnly to)
    {
        for (var day = from; day <= to; day = day.AddDays(1)) yield return day;
    }

    private static void AssertAgrees(Structure structure, DateOnly from, DateOnly to)
    {
        var timelines = structure.Timelines();
        var people = timelines.ReportingLines.Select(f => f.Person).Concat(timelines.Designations.Select(f => f.Person)).Distinct().ToList();
        foreach (var day in Days(from, to))
            foreach (var person in people)
            {
                var line = structure.ManagerOf(person, day);
                Assert.Equal(line is null ? (null, "") : (line.ManagingPosition, Managers(line.Managers)), LineOn(timelines, person, day));
                Assert.Equal(structure.DesignationsOf(person, day).Contains(Hr), HoldsOn(timelines, person, Hr, day));
            }
    }

    [Fact]
    public void The_sample_organisations_timelines_agree_with_it_on_every_date_including_acting_cover_and_the_restructure()
    {
        var sample = Accept(Structure.Empty.WithSampleOrganisation(Today));
        var timelines = sample.Timelines();

        Assert.True(timelines.ReportingLines.Select(f => f.Person).Distinct().Count() >= 24, "Almost every sample person has a manager.");
        Assert.Equal(3, timelines.Designations.Where(f => f.Held).Select(f => f.Person).Distinct().Count());
        AssertAgrees(sample, new DateOnly(Today.Year - 1, 1, 1).AddDays(-1), Today.AddDays(120));
    }

    [Fact]
    public void Timelines_follow_later_changes_such_as_someone_leaving_the_HR_unit()
    {
        var sample = Accept(Structure.Empty.WithSampleOrganisation(Today));
        var hrHolder = sample.Timelines().Designations.First(f => f.Held).Person;
        var placement = sample.PlacementsAsAt(Today).Single(p => p.Details.Person == hrHolder);
        var lastDay = Today.AddDays(10);

        var changed = Accept(sample.EndPlacement(placement.Id, placement.Revision, lastDay));

        Assert.True(HoldsOn(changed.Timelines(), hrHolder, Hr, lastDay));
        Assert.False(HoldsOn(changed.Timelines(), hrHolder, Hr, lastDay.AddDays(1)));
        AssertAgrees(changed, Today, Today.AddDays(60));
    }

    [Fact]
    public void Work_calendars_agree_with_the_structure_on_every_date_including_after_an_end()
    {
        var structure = Accept(Structure.Empty
            .KnowCalendar(CalendarId.New(), 1, Name.Parse("Aussie")!.Value, isActive: true)
            .WithSampleOrganisation(Today));
        var placed = structure.PlacementsAsAt(Today).First(p => structure.WorkCalendarOf(p.Details.Person, Today) is not null);
        structure = Accept(structure.EndPlacement(placed.Id, placed.Revision, Today.AddDays(5)));

        var calendars = structure.Timelines().WorkCalendars;

        Assert.NotEmpty(calendars);
        foreach (var day in Days(Today.AddDays(-30), Today.AddDays(30)))
            foreach (var person in structure.PlacementsAsAt(Today).Select(p => p.Details.Person).Distinct())
                Assert.Equal(structure.WorkCalendarOf(person, day), calendars.Where(f => f.Person == person && f.Effective <= day).MaxBy(f => f.Effective)?.Calendar);
    }

    [Fact]
    public void An_empty_organisation_has_empty_timelines()
    {
        var timelines = Structure.Empty.Timelines();

        Assert.Empty(timelines.ReportingLines);
        Assert.Empty(timelines.Designations);
        Assert.Empty(timelines.WorkCalendars);
    }
}
